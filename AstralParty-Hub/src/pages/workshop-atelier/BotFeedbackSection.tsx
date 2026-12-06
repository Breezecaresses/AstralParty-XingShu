import React, { useCallback, useEffect, useState } from 'react';
import {
  Bug,
  CheckCircle2,
  ChevronLeft,
  ChevronRight,
  Clock,
  Lightbulb,
  MessageSquareWarning,
  RefreshCw,
  Send,
  ShieldCheck,
  Terminal,
  ThumbsUp,
  Trash2,
  UserRound,
} from 'lucide-react';
import { PlatformUserAvatar } from '../../components/platform/PlatformUserAvatar';
import {
  createBotFeedback,
  deleteBotFeedback,
  fetchBotFeedback,
  openPlatformAuthModal,
  toggleBotFeedbackVote,
  updateBotFeedbackAdmin,
  usePlatformAccount,
  type BotFeedbackItem,
  type BotFeedbackKind,
  type BotFeedbackStatus,
} from '../../shared/platformAccountClient';

const GUEST_NICK_KEY = 'xingshu.guest.nickname.v1';

const KIND_OPTIONS: Array<{ id: BotFeedbackKind; label: string; icon: React.ReactNode }> = [
  { id: 'bug', label: 'Bug 故障', icon: <Bug size={13} /> },
  { id: 'command', label: '指令异常', icon: <Terminal size={13} /> },
  { id: 'suggestion', label: '功能建议', icon: <Lightbulb size={13} /> },
  { id: 'other', label: '其他反馈', icon: <MessageSquareWarning size={13} /> },
];

const STATUS_META: Record<BotFeedbackStatus, { label: string; cls: string }> = {
  open: { label: '待处理', cls: 'is-open' },
  investigating: { label: '排查中', cls: 'is-investigating' },
  resolved: { label: '已解决', cls: 'is-resolved' },
  closed: { label: '已关闭', cls: 'is-closed' },
};

function formatTime(ts: number): string {
  if (!ts) return '';
  const d = new Date(ts * 1000);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export const BotFeedbackSection: React.FC<{ onCountChange?: (total: number) => void }> = ({
  onCountChange,
}) => {
  const { user } = usePlatformAccount();
  const [items, setItems] = useState<BotFeedbackItem[]>([]);
  const [counts, setCounts] = useState<Record<string, number>>({ all: 0, open: 0, investigating: 0, resolved: 0, closed: 0 });
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 10;
  const [statusFilter, setStatusFilter] = useState<string>('all');
  const [loading, setLoading] = useState(true);
  const [errMsg, setErrMsg] = useState('');
  const [okMsg, setOkMsg] = useState('');

  // Form state
  const [kind, setKind] = useState<BotFeedbackKind>('bug');
  const [title, setTitle] = useState('');
  const [commandRef, setCommandRef] = useState('');
  const [detail, setDetail] = useState('');
  const [contact, setContact] = useState('');
  const [guestName, setGuestName] = useState(() => {
    try {
      return localStorage.getItem(GUEST_NICK_KEY) || '';
    } catch {
      return '';
    }
  });
  const [submitting, setSubmitting] = useState(false);

  // Admin inline edit state
  const [editingId, setEditingId] = useState<string | null>(null);
  const [adminStatus, setAdminStatus] = useState<BotFeedbackStatus>('open');
  const [adminReply, setAdminReply] = useState('');
  const [adminBusy, setAdminBusy] = useState(false);

  const loadList = useCallback(
    async (targetPage = page, targetStatus = statusFilter) => {
      setLoading(true);
      setErrMsg('');
      try {
        const res = await fetchBotFeedback({
          status: targetStatus,
          page: targetPage,
          limit: pageSize,
        });
        setItems(res.items || []);
        setTotal(res.total || 0);
        setCounts(res.counts || { all: 0, open: 0, investigating: 0, resolved: 0, closed: 0 });
        setPage(res.page || targetPage);
        onCountChange?.(res.counts?.all ?? res.total ?? 0);
      } catch (err) {
        setErrMsg(err instanceof Error ? err.message : String(err));
      } finally {
        setLoading(false);
      }
    },
    [onCountChange, page, statusFilter],
  );

  useEffect(() => {
    void loadList(1, statusFilter);
  }, [statusFilter, user?.id]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrMsg('');
    setOkMsg('');
    if (title.trim().length < 3) {
      setErrMsg('请填写至少 3 个字的反馈标题。');
      return;
    }
    if (detail.trim().length < 6) {
      setErrMsg('请尽量补充复现步骤或具体现象（至少 6 个字）。');
      return;
    }
    setSubmitting(true);
    try {
      if (!user && guestName.trim()) {
        try {
          localStorage.setItem(GUEST_NICK_KEY, guestName.trim());
        } catch {
          // Ignore storage error.
        }
      }
      await createBotFeedback({
        kind,
        title: title.trim(),
        commandRef: commandRef.trim(),
        detail: detail.trim(),
        contact: contact.trim(),
        guestName: !user ? guestName.trim() : undefined,
      });
      setTitle('');
      setCommandRef('');
      setDetail('');
      setContact('');
      setOkMsg('问题反馈已提交！我们会在排查后在此处更新处理状态与官方回复。');
      setStatusFilter('all');
      await loadList(1, 'all');
    } catch (err) {
      setErrMsg(err instanceof Error ? err.message : String(err));
    } finally {
      setSubmitting(false);
    }
  };

  const handleVote = async (fid: string) => {
    try {
      const res = await toggleBotFeedbackVote(fid);
      setItems((prev) =>
        prev.map((it) =>
          it.id === fid ? { ...it, upvotes: res.upvotes, viewerVoted: res.viewerVoted } : it,
        ),
      );
    } catch (err) {
      setErrMsg(err instanceof Error ? err.message : String(err));
    }
  };

  const handleAdminSave = async (fid: string) => {
    setAdminBusy(true);
    setErrMsg('');
    try {
      await updateBotFeedbackAdmin(fid, { status: adminStatus, adminReply });
      setEditingId(null);
      await loadList(page, statusFilter);
    } catch (err) {
      setErrMsg(err instanceof Error ? err.message : String(err));
    } finally {
      setAdminBusy(false);
    }
  };

  const handleDelete = async (fid: string) => {
    try {
      await deleteBotFeedback(fid);
      await loadList(page, statusFilter);
    } catch (err) {
      setErrMsg(err instanceof Error ? err.message : String(err));
    }
  };

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  return (
    <>
      <header className="at-bot-hero-head">
        <div className="at-bot-hero-title-row">
          <div className="at-bot-hero-icon">
            <MessageSquareWarning size={21} />
          </div>
          <h1>星枢 Bot 问题反馈</h1>
        </div>
        <p className="at-bot-hero-lead">
          遇到指令无响应、卡片图片异常、新版本角色/黑话缺失或有好点子？直接在这里提交反馈，支持点击「+1 我也遇到」置高优先级，官方处理后会实时回复并更新状态。
        </p>
      </header>

      {/* Submit Feedback Form */}
      <section id="feedback-submit" className="at-bot-section">
        <h2>提交新反馈</h2>
        <form className="at-bot-fb-form" onSubmit={(e) => void handleSubmit(e)}>
          <div className="at-bot-fb-kind-row">
            {KIND_OPTIONS.map((opt) => (
              <button
                key={opt.id}
                type="button"
                className={`at-bot-fb-kind-pill ${kind === opt.id ? 'is-active' : ''}`}
                onClick={() => setKind(opt.id)}
                data-cursor="action"
              >
                {opt.icon}
                <span>{opt.label}</span>
              </button>
            ))}
          </div>

          <div className="at-bot-fb-grid">
            <label className="at-bot-fb-field">
              <span>问题 / 建议标题 *</span>
              <input
                type="text"
                maxLength={80}
                value={title}
                onChange={(e) => setTitle(e.target.value)}
                placeholder="例如：群内发 趴手牌 偶尔提示超时 / 希望增加某指令…"
                required
              />
            </label>
            <label className="at-bot-fb-field">
              <span>涉及指令（可选）</span>
              <input
                type="text"
                maxLength={48}
                value={commandRef}
                onChange={(e) => setCommandRef(e.target.value)}
                placeholder="例如：趴手牌 / 趴登录 / 趴排行"
              />
            </label>
          </div>

          <label className="at-bot-fb-field">
            <span>详细描述与复现步骤 *</span>
            <textarea
              maxLength={1500}
              rows={4}
              value={detail}
              onChange={(e) => setDetail(e.target.value)}
              placeholder="请描述触发场景（群聊/私聊、发送的具体内容、预期与实际结果），方便快速定位修复；切勿在此填写密码或验证码。"
              required
            />
          </label>

          <div className="at-bot-fb-grid">
            <label className="at-bot-fb-field">
              <span>联系 QQ / 游戏 UID（可选，仅管理员可见）</span>
              <input
                type="text"
                maxLength={64}
                value={contact}
                onChange={(e) => setContact(e.target.value)}
                placeholder="方便需要补充排查时联系你（不会对外公开）"
              />
            </label>
            {!user ? (
              <label className="at-bot-fb-field">
                <span>访客昵称（可选，或登录星枢账号）</span>
                <div style={{ display: 'flex', gap: 8 }}>
                  <input
                    type="text"
                    maxLength={24}
                    value={guestName}
                    onChange={(e) => setGuestName(e.target.value)}
                    placeholder="默认显示星枢访客"
                    style={{ flex: 1, minWidth: 0 }}
                  />
                  <button
                    type="button"
                    className="at-bot-fb-signin-btn"
                    onClick={() => openPlatformAuthModal('login')}
                  >
                    <UserRound size={13} />
                    <span>登录</span>
                  </button>
                </div>
              </label>
            ) : (
              <div className="at-bot-fb-field">
                <span>当前提交身份</span>
                <div className="at-bot-fb-user-chip">
                  <PlatformUserAvatar
                    name={user.displayName || user.username}
                    avatarUrl={user.avatarUrl}
                    avatarColor={user.avatarColor}
                    size={22}
                    fontSize={10}
                  />
                  <span>{user.displayName || user.username}</span>
                  {user.uid ? <code>#{user.uid}</code> : null}
                </div>
              </div>
            )}
          </div>

          <div className="at-bot-fb-submit-row">
            <span className="at-bot-fb-hint">{detail.trim().length} / 1500 · 联系方式仅官方管理员可见</span>
            <button type="submit" className="at-bot-fb-submit-btn" disabled={submitting} data-cursor="action">
              <Send size={14} />
              <span>{submitting ? '提交中…' : '提交问题反馈'}</span>
            </button>
          </div>

          {errMsg && <div className="at-bot-callout is-rose" style={{ marginTop: 10, marginBottom: 0 }}>{errMsg}</div>}
          {okMsg && <div className="at-bot-callout is-mint" style={{ marginTop: 10, marginBottom: 0 }}>{okMsg}</div>}
        </form>
      </section>

      {/* Public Feedback Board */}
      <section id="feedback-board" className="at-bot-section">
        <div className="at-bot-fb-board-head">
          <h2 style={{ margin: 0 }}>反馈与处理进度</h2>
          <div className="at-bot-fb-filters">
            {[
              { id: 'all', label: `全部 (${counts.all || 0})` },
              { id: 'open', label: `待处理 (${counts.open || 0})` },
              { id: 'investigating', label: `排查中 (${counts.investigating || 0})` },
              { id: 'resolved', label: `已解决 (${counts.resolved || 0})` },
            ].map((f) => (
              <button
                key={f.id}
                type="button"
                className={`at-bot-fb-filter-btn ${statusFilter === f.id ? 'is-active' : ''}`}
                onClick={() => setStatusFilter(f.id)}
              >
                {f.label}
              </button>
            ))}
            <button
              type="button"
              className="at-bot-fb-filter-btn"
              onClick={() => void loadList(page, statusFilter)}
              title="刷新列表"
            >
              <RefreshCw size={12} />
            </button>
          </div>
        </div>

        {loading && items.length === 0 ? (
          <div className="at-bot-callout">正在加载反馈列表…</div>
        ) : items.length === 0 ? (
          <div className="at-bot-callout">当前筛选下还没有反馈记录，欢迎在上方提交第一条！</div>
        ) : (
          <div className="at-bot-fb-list">
            {items.map((item) => {
              const stMeta = STATUS_META[item.status] || STATUS_META.open;
              const kindMeta = KIND_OPTIONS.find((k) => k.id === item.kind) || KIND_OPTIONS[0];
              const isEditing = editingId === item.id;
              return (
                <article key={item.id} className="at-bot-fb-card">
                  <div className="at-bot-fb-card-top">
                    <div className="at-bot-fb-card-badges">
                      <span className={`at-bot-fb-status ${stMeta.cls}`}>
                        {item.status === 'resolved' ? <CheckCircle2 size={11} /> : <Clock size={11} />}
                        <span>{stMeta.label}</span>
                      </span>
                      <span className="at-bot-badge is-at">
                        {kindMeta.icon}
                        <span>{kindMeta.label}</span>
                      </span>
                      {item.commandRef && (
                        <code className="at-bot-inline-code">{item.commandRef}</code>
                      )}
                    </div>

                    <button
                      type="button"
                      className={`at-bot-fb-vote-btn ${item.viewerVoted ? 'is-voted' : ''}`}
                      onClick={() => void handleVote(item.id)}
                      title="我也遇到此问题 / 支持该建议"
                      data-cursor="action"
                    >
                      <ThumbsUp size={13} />
                      <span>{item.upvotes}</span>
                    </button>
                  </div>

                  <h3 className="at-bot-fb-card-title">{item.title}</h3>
                  <p className="at-bot-fb-card-detail">{item.detail}</p>

                  {item.adminReply && (
                    <div className="at-bot-fb-reply">
                      <div className="at-bot-fb-reply-head">
                        <ShieldCheck size={13} />
                        <strong>{item.repliedBy || '星枢官方'} 回复</strong>
                        {item.repliedAt ? <span>{formatTime(item.repliedAt)}</span> : null}
                      </div>
                      <p>{item.adminReply}</p>
                    </div>
                  )}

                  <div className="at-bot-fb-card-foot">
                    <div className="at-bot-fb-card-author">
                      <PlatformUserAvatar
                        name={item.authorName}
                        avatarUrl={item.authorAvatarUrl}
                        avatarColor={item.authorAvatarColor}
                        size={20}
                        fontSize={10}
                      />
                      <span>{item.authorName}</span>
                      {item.authorUid ? <code>#{item.authorUid}</code> : null}
                      <span>· {formatTime(item.createdAt)}</span>
                      {item.canManage && item.contact && (
                        <span className="at-bot-fb-contact-admin">联系：{item.contact}</span>
                      )}
                    </div>

                    <div className="at-bot-fb-card-actions">
                      {item.canManage && (
                        <button
                          type="button"
                          className="at-bot-fb-mini-btn"
                          onClick={() => {
                            if (isEditing) {
                              setEditingId(null);
                            } else {
                              setEditingId(item.id);
                              setAdminStatus(item.status);
                              setAdminReply(item.adminReply || '');
                            }
                          }}
                        >
                          <ShieldCheck size={12} />
                          <span>{isEditing ? '收起处理' : '回复 / 改状态'}</span>
                        </button>
                      )}
                      {item.canDelete && (
                        <button
                          type="button"
                          className="at-bot-fb-mini-btn is-danger"
                          onClick={() => void handleDelete(item.id)}
                        >
                          <Trash2 size={12} />
                          <span>删除</span>
                        </button>
                      )}
                    </div>
                  </div>

                  {isEditing && item.canManage && (
                    <div className="at-bot-fb-admin-box">
                      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, alignItems: 'center' }}>
                        <span style={{ fontSize: 12, fontWeight: 700 }}>处理状态：</span>
                        {(['open', 'investigating', 'resolved', 'closed'] as BotFeedbackStatus[]).map((st) => (
                          <button
                            key={st}
                            type="button"
                            className={`at-bot-fb-filter-btn ${adminStatus === st ? 'is-active' : ''}`}
                            onClick={() => setAdminStatus(st)}
                          >
                            {STATUS_META[st].label}
                          </button>
                        ))}
                      </div>
                      <textarea
                        rows={3}
                        value={adminReply}
                        onChange={(e) => setAdminReply(e.target.value)}
                        placeholder="填写官方回复说明（留空则清除回复）…"
                      />
                      <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
                        <button type="button" className="at-bot-fb-filter-btn" onClick={() => setEditingId(null)}>
                          取消
                        </button>
                        <button
                          type="button"
                          className="at-bot-fb-submit-btn"
                          disabled={adminBusy}
                          onClick={() => void handleAdminSave(item.id)}
                        >
                          {adminBusy ? '保存中…' : '保存处理结果'}
                        </button>
                      </div>
                    </div>
                  )}
                </article>
              );
            })}
          </div>
        )}

        {totalPages > 1 && (
          <div className="xs-comment-pager" style={{ marginTop: 16 }}>
            <span>第 {page} / {totalPages} 页 · 共 {total} 条反馈</span>
            <div className="xs-comment-pager-btns">
              <button
                type="button"
                className="at-bot-fb-filter-btn"
                disabled={page <= 1 || loading}
                onClick={() => void loadList(page - 1, statusFilter)}
              >
                <ChevronLeft size={13} /> 上一页
              </button>
              <button
                type="button"
                className="at-bot-fb-filter-btn"
                disabled={page >= totalPages || loading}
                onClick={() => void loadList(page + 1, statusFilter)}
              >
                下一页 <ChevronRight size={13} />
              </button>
            </div>
          </div>
        )}
      </section>
    </>
  );
};
