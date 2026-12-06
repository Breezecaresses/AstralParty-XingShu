import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  ChevronLeft,
  ChevronRight,
  MessageSquare,
  Pin,
  RefreshCw,
  Reply,
  Send,
  ShieldCheck,
  Trash2,
  UserRound,
  X,
} from 'lucide-react';
import { useTranslation } from '../../i18n';
import {
  createModComment,
  deleteModComment,
  fetchModComments,
  openPlatformAuthModal,
  togglePinModComment,
  usePlatformAccount,
  type ModCommentItem,
} from '../../shared/platformAccountClient';
import { PlatformUserAvatar } from './PlatformUserAvatar';
import './mod-comments.css';

interface ModCommentSectionProps {
  modId: string;
}

const GUEST_NICK_KEY = 'xingshu.guest.nickname.v1';

function formatMessageTime(ts: number, zh: boolean): string {
  if (!ts) return '';
  const nowSec = Math.floor(Date.now() / 1000);
  const diff = Math.max(0, nowSec - ts);
  if (diff < 60) return zh ? '刚刚' : 'just now';
  if (diff < 3600) return zh ? `${Math.floor(diff / 60)} 分钟前` : `${Math.floor(diff / 60)}m ago`;
  const d = new Date(ts * 1000);
  const pad = (n: number) => String(n).padStart(2, '0');
  const now = new Date();
  if (d.getFullYear() === now.getFullYear()) {
    return zh
      ? `${d.getMonth() + 1}月${d.getDate()}日 ${pad(d.getHours())}:${pad(d.getMinutes())}`
      : `${d.getMonth() + 1}/${d.getDate()} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
  }
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export const ModCommentSection: React.FC<ModCommentSectionProps> = ({ modId }) => {
  const { locale } = useTranslation();
  const zh = locale === 'zh-CN';
  const { user } = usePlatformAccount();

  const [items, setItems] = useState<ModCommentItem[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 10;
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState('');
  const [content, setContent] = useState('');
  const [guestName, setGuestName] = useState(() => {
    try {
      return localStorage.getItem(GUEST_NICK_KEY) || '';
    } catch {
      return '';
    }
  });
  const [replyTarget, setReplyTarget] = useState<ModCommentItem | null>(null);
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
  const textareaRef = useRef<HTMLTextAreaElement | null>(null);

  const loadComments = useCallback(
    async (targetPage = page) => {
      setLoading(true);
      setErrorMsg('');
      try {
        const res = await fetchModComments(modId, targetPage, pageSize);
        setItems(res.items || []);
        setTotal(res.total || 0);
        setPage(res.page || targetPage);
      } catch (err) {
        setErrorMsg(err instanceof Error ? err.message : String(err));
      } finally {
        setLoading(false);
      }
    },
    [modId, page],
  );

  useEffect(() => {
    setPage(1);
    setReplyTarget(null);
    setConfirmDeleteId(null);
    void loadComments(1);
  }, [modId, user?.id]);

  const handleSubmit = async (e?: React.FormEvent) => {
    e?.preventDefault();
    const trimmed = content.trim();
    if (trimmed.length < 2) {
      setErrorMsg(zh ? '留言内容至少需要 2 个字符。' : 'Message must be at least 2 characters.');
      return;
    }
    setSubmitting(true);
    setErrorMsg('');
    try {
      if (!user && guestName.trim()) {
        try {
          localStorage.setItem(GUEST_NICK_KEY, guestName.trim());
        } catch {
          // Ignore storage error.
        }
      }
      await createModComment(modId, {
        content: trimmed,
        parentId: replyTarget?.id || null,
        guestName: !user ? guestName.trim() : undefined,
      });
      setContent('');
      setReplyTarget(null);
      await loadComments(1);
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : String(err));
    } finally {
      setSubmitting(false);
    }
  };

  const handleDelete = async (commentId: string) => {
    setErrorMsg('');
    try {
      await deleteModComment(modId, commentId);
      setConfirmDeleteId(null);
      await loadComments(page);
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : String(err));
    }
  };

  const handlePin = async (commentId: string) => {
    setErrorMsg('');
    try {
      await togglePinModComment(modId, commentId);
      await loadComments(page);
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : String(err));
    }
  };

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  return (
    <section id="mod-comments" className="xs-comments-section" aria-label={zh ? '模组留言' : 'Mod Messages'}>
      <div className="xs-comments-head">
        <h2 className="xs-comments-title">
          <MessageSquare size={16} />
          <span>{zh ? '模组留言' : 'Comments'}</span>
          <span className="xs-comments-count">{zh ? `${total} 条留言` : total}</span>
        </h2>
        <button
          type="button"
          className="mr-btn-outline"
          style={{ height: 28, padding: '0 9px', fontSize: 12 }}
          onClick={() => void loadComments(page)}
          disabled={loading}
          title={zh ? '刷新留言' : 'Refresh'}
        >
          <RefreshCw size={12} />
          <span>{zh ? '刷新' : 'Refresh'}</span>
        </button>
      </div>

      {/* Inline Composer: Left Avatar + Right Input */}
      <form className="xs-comment-composer" onSubmit={(e) => void handleSubmit(e)}>
        <div className="xs-comment-composer-avatar">
          <PlatformUserAvatar
            name={user ? user.displayName || user.username : guestName.trim() || '访'}
            avatarUrl={user?.avatarUrl}
            avatarColor={user?.avatarColor || '#2d52b8'}
            size={36}
            fontSize={14}
          />
        </div>

        <div className="xs-comment-composer-main">
          {replyTarget && (
            <div className="xs-comment-reply-banner">
              <span>
                {zh ? '回复 ' : 'Reply to '}
                <strong>@{replyTarget.authorName}</strong>：{replyTarget.content.slice(0, 60)}
                {replyTarget.content.length > 60 ? '…' : ''}
              </span>
              <button
                type="button"
                className="xs-comment-reply-cancel"
                onClick={() => setReplyTarget(null)}
                aria-label={zh ? '取消回复' : 'Cancel reply'}
              >
                <X size={13} />
              </button>
            </div>
          )}

          <textarea
            ref={textareaRef}
            className="xs-comment-textarea"
            maxLength={800}
            value={content}
            onChange={(e) => setContent(e.target.value)}
            onKeyDown={(e) => {
              if ((e.ctrlKey || e.metaKey) && e.key === 'Enter' && !submitting) {
                e.preventDefault();
                void handleSubmit();
              }
            }}
            placeholder={zh ? '添加一条留言…' : 'Add a comment…'}
          />

          <div className="xs-comment-composer-foot">
            <div className="xs-comment-guest-row">
              {!user ? (
                <>
                  <input
                    type="text"
                    className="xs-comment-guest-input"
                    maxLength={24}
                    value={guestName}
                    onChange={(e) => setGuestName(e.target.value)}
                    placeholder={zh ? '昵称（可选）' : 'Nickname (optional)'}
                    aria-label={zh ? '访客昵称' : 'Guest nickname'}
                  />
                  <button
                    type="button"
                    className="mr-btn-outline"
                    style={{ height: 30, padding: '0 9px', fontSize: 12 }}
                    onClick={() => openPlatformAuthModal('login')}
                  >
                    <UserRound size={12} />
                    <span>{zh ? '登录' : 'Sign in'}</span>
                  </button>
                </>
              ) : (
                <span className="xs-comment-hint">
                  {user.displayName || user.username}
                  {user.uid ? ` #${user.uid}` : ''} · {content.trim().length}/800
                </span>
              )}
              {!user && <span className="xs-comment-hint">{content.trim().length}/800</span>}
            </div>

            <button
              type="submit"
              className="mr-btn-emerald"
              style={{ height: 32, padding: '0 13px', fontSize: 12.5 }}
              disabled={submitting || content.trim().length < 2}
            >
              <Send size={13} />
              <span>{submitting ? (zh ? '发送中…' : 'Posting…') : zh ? '发表留言' : 'Post'}</span>
            </button>
          </div>

          {errorMsg && <p className="xs-comment-error">{errorMsg}</p>}
        </div>
      </form>

      {/* Hairline-Separated Message List */}
      {loading && items.length === 0 ? (
        <div className="xs-comment-empty">{zh ? '正在加载留言…' : 'Loading…'}</div>
      ) : items.length === 0 ? (
        <div className="xs-comment-empty">
          {zh ? '暂无留言，来写下第一条吧。' : 'No comments yet.'}
        </div>
      ) : (
        <div className="xs-comment-list">
          {items.map((c) => (
            <article key={c.id} className={`xs-comment-row ${c.isPinned ? 'is-pinned' : ''}`}>
              <PlatformUserAvatar
                name={c.authorName}
                avatarUrl={c.authorAvatarUrl}
                avatarColor={c.authorAvatarColor}
                size={36}
                fontSize={14}
              />
              <div className="xs-comment-body-wrap">
                <div className="xs-comment-meta">
                  <span className="xs-comment-author">{c.authorName}</span>
                  {c.authorIsOwner && (
                    <span className="xs-comment-badge is-owner">{zh ? '作者' : 'Author'}</span>
                  )}
                  {c.authorIsOfficial && (
                    <span className="xs-comment-badge is-official">
                      <ShieldCheck size={10} />
                      <span>{zh ? '官方' : 'Official'}</span>
                    </span>
                  )}
                  {c.isPinned && (
                    <span className="xs-comment-badge is-pinned">
                      <Pin size={10} />
                      <span>{zh ? '置顶' : 'Pinned'}</span>
                    </span>
                  )}
                  {c.authorUid ? <span className="xs-comment-uid">#{c.authorUid}</span> : null}
                  <time className="xs-comment-time">{formatMessageTime(c.createdAt, zh)}</time>
                </div>

                {c.replyTo && (
                  <div className="xs-comment-quote">
                    <strong>@{c.replyTo.authorName}</strong>：{c.replyTo.excerpt}
                  </div>
                )}

                <p className="xs-comment-text">{c.content}</p>

                <div className="xs-comment-actions">
                  <button
                    type="button"
                    className="xs-comment-act-btn"
                    onClick={() => {
                      setReplyTarget(c);
                      textareaRef.current?.focus();
                      textareaRef.current?.scrollIntoView({ behavior: 'smooth', block: 'center' });
                    }}
                  >
                    <Reply size={11} />
                    <span>{zh ? '回复' : 'Reply'}</span>
                  </button>

                  {c.canPin && (
                    <button
                      type="button"
                      className="xs-comment-act-btn"
                      onClick={() => void handlePin(c.id)}
                    >
                      <Pin size={11} />
                      <span>{c.isPinned ? (zh ? '取消置顶' : 'Unpin') : zh ? '置顶' : 'Pin'}</span>
                    </button>
                  )}

                  {c.canDelete && (
                    confirmDeleteId === c.id ? (
                      <>
                        <button
                          type="button"
                          className="xs-comment-act-btn is-danger"
                          onClick={() => void handleDelete(c.id)}
                        >
                          <Trash2 size={11} />
                          <span>{zh ? '确认删除' : 'Confirm'}</span>
                        </button>
                        <button
                          type="button"
                          className="xs-comment-act-btn"
                          onClick={() => setConfirmDeleteId(null)}
                        >
                          <span>{zh ? '取消' : 'Cancel'}</span>
                        </button>
                      </>
                    ) : (
                      <button
                        type="button"
                        className="xs-comment-act-btn is-danger"
                        onClick={() => setConfirmDeleteId(c.id)}
                      >
                        <Trash2 size={11} />
                        <span>{zh ? '删除' : 'Delete'}</span>
                      </button>
                    )
                  )}
                </div>
              </div>
            </article>
          ))}
        </div>
      )}

      {totalPages > 1 && (
        <div className="xs-comment-pager">
          <span>
            {zh ? `第 ${page} / ${totalPages} 页 · 共 ${total} 条` : `Page ${page} / ${totalPages} (${total})`}
          </span>
          <div className="xs-comment-pager-btns">
            <button
              type="button"
              className="mr-btn-outline"
              style={{ height: 28, padding: '0 9px', fontSize: 12 }}
              disabled={page <= 1 || loading}
              onClick={() => void loadComments(page - 1)}
            >
              <ChevronLeft size={12} />
              <span>{zh ? '上一页' : 'Prev'}</span>
            </button>
            <button
              type="button"
              className="mr-btn-outline"
              style={{ height: 28, padding: '0 9px', fontSize: 12 }}
              disabled={page >= totalPages || loading}
              onClick={() => void loadComments(page + 1)}
            >
              <span>{zh ? '下一页' : 'Next'}</span>
              <ChevronRight size={12} />
            </button>
          </div>
        </div>
      )}
    </section>
  );
};
