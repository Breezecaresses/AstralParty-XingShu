import React, { useEffect, useMemo, useRef, useState } from 'react';
import {
  BookOpen,
  Bot,
  Check,
  ChevronRight,
  Compass,
  Copy,
  Eye,
  ExternalLink,
  Gamepad2,
  HelpCircle,
  KeyRound,
  LayoutGrid,
  ListTree,
  MessageCircle,
  MessageSquareWarning,
  Rocket,
  Search,
  ShieldCheck,
  Sparkles,
  Swords,
  Trophy,
  UserCheck,
  X,
} from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';
import {
  BOT_CATEGORIES,
  BOT_DISCORD_INVITE,
  BOT_EXPERIENCE_GROUPS,
  BOT_FAQS,
  type BotAuthRequirement,
  type BotCategorySpec,
  type BotCommandItem,
} from './botGuideData';
import { BotFeedbackSection } from './BotFeedbackSection';
import './bot-guide.css';

type DocSectionId = 'start' | 'overview' | 'faq' | 'feedback' | string;

interface TocEntry {
  id: string;
  label: string;
}

const CATEGORY_ICONS: Record<string, React.ReactNode> = {
  profile: <UserCheck size={15} />,
  match: <Swords size={15} />,
  account: <KeyRound size={15} />,
  social: <ShieldCheck size={15} />,
  rank: <Trophy size={15} />,
  watch: <Eye size={15} />,
  catalog: <Sparkles size={15} />,
  entertainment: <Gamepad2 size={15} />,
  tools: <Compass size={15} />,
};

const AUTH_BADGE_META: Record<BotAuthRequirement, { label: string; cls: string }> = {
  public: { label: '免登录', cls: 'is-public' },
  uid: { label: '绑 UID 可用', cls: 'is-uid' },
  login: { label: '需趴登录', cls: 'is-login' },
};

const ORDERED_SECTIONS: Array<{ id: DocSectionId; label: string }> = [
  { id: 'start', label: '快速开始' },
  { id: 'overview', label: '指令总览' },
  ...BOT_CATEGORIES.map((c) => ({ id: c.id, label: c.navTitle })),
  { id: 'faq', label: '常见问题 FAQ' },
  { id: 'feedback', label: '问题反馈' },
];

/** Renders inline `code` segments wrapped in backticks safely without dangerouslySetInnerHTML. */
function renderInlineCode(text: string): React.ReactNode {
  const parts = text.split(/(`[^`]+`)/g);
  return parts.map((part, idx) => {
    if (part.startsWith('`') && part.endsWith('`') && part.length >= 2) {
      return (
        <code key={idx} className="at-bot-inline-code">
          {part.slice(1, -1)}
        </code>
      );
    }
    return <React.Fragment key={idx}>{part}</React.Fragment>;
  });
}

export const BotGuidePage: React.FC = () => {
  const [searchParams, setSearchParams] = useSearchParams();
  const rawSection = (searchParams.get('section') || 'start').trim();
  const validSectionIds = useMemo(() => new Set(ORDERED_SECTIONS.map((s) => s.id)), []);
  const activeSection: DocSectionId = validSectionIds.has(rawSection) ? rawSection : 'start';

  const [searchText, setSearchText] = useState('');
  const [copiedKey, setCopiedKey] = useState<string | null>(null);
  const [activeAnchor, setActiveAnchor] = useState<string>('');
  const [feedbackCount, setFeedbackCount] = useState<number | null>(null);
  const copyTimerRef = useRef<number | null>(null);
  const searchInputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    if (typeof document !== 'undefined') {
      document.title = '星枢 QQ Bot 指令使用教程 · 星枢工坊';
    }
  }, []);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === '/' && !['INPUT', 'TEXTAREA', 'SELECT'].includes(document.activeElement?.tagName || '')) {
        e.preventDefault();
        searchInputRef.current?.focus();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, []);

  const handleCopy = (key: string, value: string) => {
    const mark = () => {
      setCopiedKey(key);
      if (copyTimerRef.current !== null) window.clearTimeout(copyTimerRef.current);
      copyTimerRef.current = window.setTimeout(() => setCopiedKey(null), 1600);
    };
    if (typeof navigator !== 'undefined' && navigator.clipboard?.writeText) {
      navigator.clipboard.writeText(value).then(mark).catch(() => {
        try {
          const ta = document.createElement('textarea');
          ta.value = value;
          ta.style.position = 'fixed';
          ta.style.opacity = '0';
          document.body.appendChild(ta);
          ta.select();
          document.execCommand('copy');
          document.body.removeChild(ta);
          mark();
        } catch {
          // Ignore clipboard error.
        }
      });
    } else {
      mark();
    }
  };

  const selectSection = (nextId: DocSectionId) => {
    setSearchText('');
    setActiveAnchor('');
    if (nextId === 'start') {
      setSearchParams({}, { replace: false });
    } else {
      setSearchParams({ section: nextId }, { replace: false });
    }
    window.scrollTo({ top: 0, behavior: 'smooth' });
  };

  const scrollToAnchor = (anchorId: string) => {
    setActiveAnchor(anchorId);
    const target = document.getElementById(anchorId);
    if (target) {
      target.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }
  };

  const activeCategory: BotCategorySpec | undefined = useMemo(
    () => BOT_CATEGORIES.find((c) => c.id === activeSection),
    [activeSection],
  );

  // Instant full-text search across all commands & FAQs
  const searchQuery = searchText.trim().toLowerCase();
  const searchResults = useMemo(() => {
    if (!searchQuery) return { commands: [] as Array<{ category: BotCategorySpec; item: BotCommandItem }>, faqs: [] as typeof BOT_FAQS };
    const matchedCmds: Array<{ category: BotCategorySpec; item: BotCommandItem }> = [];
    for (const cat of BOT_CATEGORIES) {
      for (const item of cat.commands) {
        const hay = [
          cat.title,
          cat.navTitle,
          item.command,
          ...(item.aliases || []),
          item.summary,
          item.details,
          ...item.examples.flatMap((ex) => [ex.cmd, ex.note]),
          ...(item.tips || []),
        ]
          .join(' ')
          .toLowerCase();
        if (hay.includes(searchQuery)) {
          matchedCmds.push({ category: cat, item });
        }
      }
    }
    const matchedFaqs = BOT_FAQS.filter((f) =>
      [f.question, f.answer, ...(f.bullets || [])].join(' ').toLowerCase().includes(searchQuery),
    );
    return { commands: matchedCmds, faqs: matchedFaqs };
  }, [searchQuery]);

  // Right-side TOC entries for the active section
  const tocEntries: TocEntry[] = useMemo(() => {
    if (searchQuery) {
      return [
        { id: 'search-cmds', label: `匹配指令 (${searchResults.commands.length})` },
        { id: 'search-faqs', label: `相关问答 (${searchResults.faqs.length})` },
      ];
    }
    if (activeSection === 'start') {
      return [
        { id: 'start-invite', label: '体验群与接入方式' },
        { id: 'start-steps', label: '首次使用三步上手' },
        { id: 'start-noat', label: '群内开启免 @ 全量消息' },
        { id: 'start-modes', label: '仅 @ 模式与响应规则' },
      ];
    }
    if (activeSection === 'overview') {
      return [
        { id: 'overview-table', label: '按分类查找功能' },
        { id: 'overview-auth', label: '三类指令权限说明' },
        { id: 'overview-syntax', label: '指令参数与黑话怎么写？' },
      ];
    }
    if (activeSection === 'faq') {
      return BOT_FAQS.map((f) => ({ id: f.id, label: f.question }));
    }
    if (activeSection === 'feedback') {
      return [
        { id: 'feedback-submit', label: '提交新反馈' },
        { id: 'feedback-board', label: '反馈与处理进度' },
      ];
    }
    if (activeCategory) {
      return activeCategory.commands.map((c) => ({ id: `cmd-${c.id}`, label: c.command }));
    }
    return [];
  }, [activeCategory, activeSection, searchQuery, searchResults.commands.length, searchResults.faqs.length]);

  const currentIdx = ORDERED_SECTIONS.findIndex((s) => s.id === activeSection);
  const prevSection = currentIdx > 0 ? ORDERED_SECTIONS[currentIdx - 1] : null;
  const nextSection = currentIdx >= 0 && currentIdx < ORDERED_SECTIONS.length - 1 ? ORDERED_SECTIONS[currentIdx + 1] : null;

  const renderCommandCard = (item: BotCommandItem, categoryBadge?: string) => {
    const authMeta = AUTH_BADGE_META[item.auth];
    const primaryCopyText = item.examples[0]?.cmd || item.command.split(/[ /·]/)[0];
    const primaryKey = `cmd-${item.id}-main`;
    return (
      <article key={item.id} id={`cmd-${item.id}`} className="at-bot-cmd-card">
        <div className="at-bot-cmd-head">
          <div className="at-bot-cmd-title-group">
            <button
              type="button"
              className={`at-bot-cmd-code ${copiedKey === primaryKey ? 'is-copied' : ''}`}
              title={`点击复制示例指令：${primaryCopyText}`}
              onClick={() => handleCopy(primaryKey, primaryCopyText)}
              data-cursor="action"
            >
              <span>{item.command}</span>
              {copiedKey === primaryKey ? <Check size={13} /> : <Copy size={12} style={{ opacity: 0.65 }} />}
            </button>
            {categoryBadge && <span className="at-bot-badge is-at">{categoryBadge}</span>}
          </div>
          <div className="at-bot-cmd-badges">
            <span className={`at-bot-badge ${authMeta.cls}`}>{authMeta.label}</span>
            {item.supportsAt && <span className="at-bot-badge is-at">支持 @群友</span>}
          </div>
        </div>

        <p className="at-bot-cmd-summary">{item.summary}</p>
        <p className="at-bot-cmd-details">{renderInlineCode(item.details)}</p>

        {item.aliases && item.aliases.length > 0 && (
          <div className="at-bot-cmd-aliases">
            <span>常用别名 / 变体：</span>
            {item.aliases.map((al) => {
              const aKey = `alias-${item.id}-${al}`;
              return (
                <button
                  key={al}
                  type="button"
                  className="at-bot-alias-pill"
                  title={`点击复制 ${al}`}
                  onClick={() => handleCopy(aKey, al)}
                  data-cursor="action"
                >
                  {copiedKey === aKey ? '✓ 已复制' : al}
                </button>
              );
            })}
          </div>
        )}

        <div className="at-bot-examples">
          {item.examples.map((ex, idx) => {
            const eKey = `ex-${item.id}-${idx}`;
            const isCopied = copiedKey === eKey;
            return (
              <div key={idx} className="at-bot-example-row">
                <button
                  type="button"
                  className={`at-bot-example-btn ${isCopied ? 'is-copied' : ''}`}
                  title={`点击复制：${ex.cmd}`}
                  onClick={() => handleCopy(eKey, ex.cmd)}
                  data-cursor="action"
                >
                  <span>{ex.cmd}</span>
                  {isCopied ? <Check size={12} /> : <Copy size={11} style={{ opacity: 0.6 }} />}
                </button>
                <span className="at-bot-example-note">{ex.note}</span>
              </div>
            );
          })}
        </div>

        {item.tips && item.tips.length > 0 && (
          <div className="at-bot-cmd-tip">
            {item.tips.map((t, idx) => (
              <div key={idx}>💡 {renderInlineCode(t)}</div>
            ))}
          </div>
        )}
      </article>
    );
  };

  const totalCmdCount = useMemo(
    () => BOT_CATEGORIES.reduce((sum, c) => sum + c.commands.length, 0),
    [],
  );

  return (
    <div className="at-bot-page">
      <div className="at-bot-shell">
        {/* ================= LEFT SIDEBAR ================= */}
        <aside className="at-bot-sidebar" aria-label="星枢 Bot 教程目录">
          <div className="at-bot-search-box">
            <Search size={14} />
            <input
              ref={searchInputRef}
              type="text"
              value={searchText}
              onChange={(e) => setSearchText(e.target.value)}
              placeholder="搜索指令、别名或黑话 ( / )"
              aria-label="搜索星枢 Bot 指令"
            />
            {searchText && (
              <button
                type="button"
                className="at-bot-search-clear"
                onClick={() => setSearchText('')}
                aria-label="清空搜索"
              >
                <X size={13} />
              </button>
            )}
          </div>

          <div className="at-bot-nav-group">
            <div className="at-bot-nav-group-label">入门指南</div>
            <button
              type="button"
              className={`at-bot-nav-btn ${!searchQuery && activeSection === 'start' ? 'is-active' : ''}`}
              onClick={() => selectSection('start')}
              data-cursor="action"
            >
              <span className="at-bot-nav-btn-left">
                <Rocket size={15} />
                <span>快速开始</span>
              </span>
            </button>
            <button
              type="button"
              className={`at-bot-nav-btn ${!searchQuery && activeSection === 'overview' ? 'is-active' : ''}`}
              onClick={() => selectSection('overview')}
              data-cursor="action"
            >
              <span className="at-bot-nav-btn-left">
                <LayoutGrid size={15} />
                <span>指令总览</span>
              </span>
              <span className="at-bot-nav-count">{totalCmdCount}</span>
            </button>
            <button
              type="button"
              className={`at-bot-nav-btn ${!searchQuery && activeSection === 'faq' ? 'is-active' : ''}`}
              onClick={() => selectSection('faq')}
              data-cursor="action"
            >
              <span className="at-bot-nav-btn-left">
                <HelpCircle size={15} />
                <span>常见问题 FAQ</span>
              </span>
              <span className="at-bot-nav-count">{BOT_FAQS.length}</span>
            </button>
            <button
              type="button"
              className={`at-bot-nav-btn ${!searchQuery && activeSection === 'feedback' ? 'is-active' : ''}`}
              onClick={() => selectSection('feedback')}
              data-cursor="action"
            >
              <span className="at-bot-nav-btn-left">
                <MessageSquareWarning size={15} />
                <span>问题反馈</span>
              </span>
              {feedbackCount !== null && <span className="at-bot-nav-count">{feedbackCount}</span>}
            </button>
          </div>

          <div className="at-bot-nav-group">
            <div className="at-bot-nav-group-label">按功能分类</div>
            {BOT_CATEGORIES.map((cat) => (
              <button
                key={cat.id}
                type="button"
                className={`at-bot-nav-btn ${!searchQuery && activeSection === cat.id ? 'is-active' : ''}`}
                onClick={() => selectSection(cat.id)}
                data-cursor="action"
              >
                <span className="at-bot-nav-btn-left">
                  {CATEGORY_ICONS[cat.id] || <BookOpen size={15} />}
                  <span>{cat.navTitle}</span>
                </span>
                <span className="at-bot-nav-count">{cat.commands.length}</span>
              </button>
            ))}
          </div>
        </aside>

        {/* ================= CENTER DOCUMENT CANVAS ================= */}
        <main className="at-bot-main">
          <nav className="at-bot-breadcrumb" aria-label="面包屑导航">
            <Link to="/dashboard">星枢工坊</Link>
            <ChevronRight size={13} />
            <button type="button" onClick={() => selectSection('start')}>
              星枢 Bot 教程
            </button>
            <ChevronRight size={13} />
            <span style={{ color: 'var(--at-ink)' }}>
              {searchQuery
                ? `搜索：${searchText.trim()}`
                : activeSection === 'start'
                  ? '快速开始'
                  : activeSection === 'overview'
                    ? '指令总览'
                    : activeSection === 'faq'
                      ? '常见问题 FAQ'
                      : activeSection === 'feedback'
                        ? '问题反馈'
                        : activeCategory?.navTitle}
            </span>
          </nav>

          {/* ---------- SEARCH RESULTS VIEW ---------- */}
          {searchQuery ? (
            <>
              <header className="at-bot-hero-head">
                <div className="at-bot-hero-title-row">
                  <div className="at-bot-hero-icon is-cobalt">
                    <Search size={20} />
                  </div>
                  <h1>搜索结果：「{searchText.trim()}」</h1>
                </div>
                <p className="at-bot-hero-lead">
                  共找到 <strong>{searchResults.commands.length}</strong> 条相关指令与{' '}
                  <strong>{searchResults.faqs.length}</strong> 条常见问题；点击任意指令胶囊即可一键复制。
                </p>
              </header>

              <section id="search-cmds" className="at-bot-section">
                <h2>匹配的指令</h2>
                {searchResults.commands.length === 0 ? (
                  <div className="at-bot-callout">
                    未找到包含「{searchText.trim()}」的指令。可以试试搜 <strong>手牌</strong>、<strong>战绩</strong>、
                    <strong>扫店</strong>、<strong>开车</strong>、<strong>焚决</strong> 或 <strong>视奸</strong>。
                  </div>
                ) : (
                  <div className="at-bot-cmd-list">
                    {searchResults.commands.map(({ category, item }) => renderCommandCard(item, category.navTitle))}
                  </div>
                )}
              </section>

              {searchResults.faqs.length > 0 && (
                <section id="search-faqs" className="at-bot-section">
                  <h2>相关常见问题</h2>
                  <div className="at-bot-faq-list">
                    {searchResults.faqs.map((f) => (
                      <article key={f.id} className="at-bot-faq-card">
                        <h3>{f.question}</h3>
                        <p>{renderInlineCode(f.answer)}</p>
                        {f.bullets && (
                          <ul>
                            {f.bullets.map((b, i) => (
                              <li key={i}>{renderInlineCode(b)}</li>
                            ))}
                          </ul>
                        )}
                      </article>
                    ))}
                  </div>
                </section>
              )}
            </>
          ) : activeSection === 'start' ? (
            /* ---------- START / QUICKSTART SECTION ---------- */
            <>
              <header className="at-bot-hero-head">
                <div className="at-bot-hero-title-row">
                  <div className="at-bot-hero-icon">
                    <Bot size={22} />
                  </div>
                  <h1>开始使用星枢 QQ Bot</h1>
                </div>
                <p className="at-bot-hero-lead">
                  初次见面，请多指教！星枢官方 QQ 机器人专为《吉星派对》玩家打造，支持免登录查战绩复盘、五难度纯云端/官方全量场次、六难度角色榜与实时 38 角色统计海报、实时手牌筹码、334 词条全图鉴矩阵猜谜、416 枚藏品抽卡、抽群友老婆、网易云会员点歌与塔罗占卜，也支持安全授权解锁网页棋盘、一键清日常、极速小镇与离线每日托管。
                </p>
              </header>

              <section id="start-invite" className="at-bot-section">
                <h2>体验群与接入方式</h2>
                <p>
                  你可以直接加入下方星枢官方交流群零门槛体验全部指令（已开启全量免 @），或在群内联系管理员了解将星枢 Bot 接入你的亲友车队群。
                </p>

                <div className="at-bot-invite-grid">
                  {BOT_EXPERIENCE_GROUPS.map((g) => {
                    const key = `grp-${g.id}`;
                    const isCopied = copiedKey === key;
                    return (
                      <button
                        key={g.id}
                        type="button"
                        className={`at-bot-invite-card ${isCopied ? 'is-copied' : ''}`}
                        onClick={() => handleCopy(key, g.qq)}
                        data-cursor="action"
                      >
                        <div className="at-bot-invite-avatar">
                          <MessageCircle size={20} />
                        </div>
                        <div className="at-bot-invite-body">
                          <div className="at-bot-invite-title">
                            <span>{g.name}</span>
                            <code>{isCopied ? '✓ 已复制' : g.qq}</code>
                          </div>
                          <div className="at-bot-invite-sub">{g.note}</div>
                        </div>
                      </button>
                    );
                  })}

                  <a
                    href={BOT_DISCORD_INVITE}
                    target="_blank"
                    rel="noreferrer"
                    className="at-bot-invite-card"
                    data-cursor="action"
                  >
                    <div className="at-bot-invite-avatar" style={{ color: 'var(--at-cobalt)' }}>
                      <ExternalLink size={19} />
                    </div>
                    <div className="at-bot-invite-body">
                      <div className="at-bot-invite-title">
                        <span>Discord 社区</span>
                        <code>discord.gg/dxVS6ZF393</code>
                      </div>
                      <div className="at-bot-invite-sub">国际服 / 海外玩家交流与最新动态同步</div>
                    </div>
                  </a>
                </div>
              </section>

              <section id="start-steps" className="at-bot-section">
                <h2>首次使用三步上手</h2>
                <div className="at-bot-steps">
                  <div className="at-bot-step">
                    <span className="at-bot-step-num">1</span>
                    <div className="at-bot-step-content">
                      <strong>发一条帮助或直接绑定游戏 UID（免登录）</strong>
                      <span>
                        在群里或私聊直接发送{' '}
                        <code className="at-bot-inline-code">/帮助</code> 打开蓝字快捷菜单；或发送{' '}
                        <code className="at-bot-inline-code">uid你的游戏UID</code>（例如{' '}
                        <code className="at-bot-inline-code">uid1556514</code>）完成绑定。
                      </span>
                    </div>
                  </div>
                  <div className="at-bot-step">
                    <span className="at-bot-step-num">2</span>
                    <div className="at-bot-step-content">
                      <strong>立刻解锁战绩、六难度排行、实时手牌与娱乐猜谜</strong>
                      <span>
                        绑好 UID 后即可直接发 <code className="at-bot-inline-code">/战绩</code>、
                        <code className="at-bot-inline-code">趴场次</code>、
                        <code className="at-bot-inline-code">趴手牌</code>、
                        <code className="at-bot-inline-code">趴排行</code>、
                        <code className="at-bot-inline-code">/趴全角色排行图</code>、
                        <code className="at-bot-inline-code">趴猜全图鉴</code> 与{' '}
                        <code className="at-bot-inline-code">/娱乐菜单</code>，全程无需登录账号。
                      </span>
                    </div>
                  </div>
                  <div className="at-bot-step">
                    <span className="at-bot-step-num">3</span>
                    <div className="at-bot-step-content">
                      <strong>按需发送「趴登录」解锁网页棋盘、一键日常与离线托管</strong>
                      <span>
                        想使用 <code className="at-bot-inline-code">趴网页</code> 免密直连网页棋盘、同步全量收藏，或使用一键{' '}
                        <code className="at-bot-inline-code">趴日常</code>（扫店/领邮件/任务/通行证/签到）、{' '}
                        <code className="at-bot-inline-code">趴小镇</code> /{' '}
                        <code className="at-bot-inline-code">趴托管</code> 时，发送{' '}
                        <code className="at-bot-inline-code">趴登录</code> 在一次性 HTTPS 授权页完成登录即可。
                      </span>
                    </div>
                  </div>
                </div>
              </section>

              <section id="start-noat" className="at-bot-section">
                <h2>群内开启免 @ 全量消息（推荐）</h2>
                <div className="at-bot-callout is-mint">
                  <strong>为什么推荐开启？</strong> 开启后在群里发{' '}
                  <code className="at-bot-inline-code">趴手牌</code>、
                  <code className="at-bot-inline-code">uid</code>、
                  <code className="at-bot-inline-code">/战绩</code> 无需每次都{' '}
                  <code className="at-bot-inline-code">@星枢</code>，并且可以使用{' '}
                  <code className="at-bot-inline-code">uid @群友</code> /{' '}
                  <code className="at-bot-inline-code">趴开黑 @群友</code> 等多人联动指令！
                </div>
                <div className="at-bot-steps">
                  <div className="at-bot-step">
                    <span className="at-bot-step-num">1</span>
                    <div className="at-bot-step-content">
                      <strong>群主打开「群设置」→「群机器人 / 机器人管理」</strong>
                      <span>仅群主拥有此开关权限；可在群里直接发 <code className="at-bot-inline-code">/免at</code> 随时调出指引卡片。</span>
                    </div>
                  </div>
                  <div className="at-bot-step">
                    <span className="at-bot-step-num">2</span>
                    <div className="at-bot-step-content">
                      <strong>选择「星枢」→ 打开「全量消息 / 主动消息」开关</strong>
                      <span>开启后平台才会把群内免 @ 功能指令推送给星枢服务端。</span>
                    </div>
                  </div>
                  <div className="at-bot-step">
                    <span className="at-bot-step-num">3</span>
                    <div className="at-bot-step-content">
                      <strong>放心使用，不打扰日常闲聊</strong>
                      <span>开启全量消息后，仅明确的功能指令免 @ 响应；普通群聊仍保持安静，不会乱插话。</span>
                    </div>
                  </div>
                </div>
              </section>

              <section id="start-modes" className="at-bot-section">
                <h2>仅 @ 模式与指令响应说明</h2>
                <p>
                  星枢默认遵循安静克制的群聊礼仪：所有明确功能指令（如{' '}
                  <code className="at-bot-inline-code">uid</code>、
                  <code className="at-bot-inline-code">趴手牌</code>、
                  <code className="at-bot-inline-code">趴排行</code>、
                  <code className="at-bot-inline-code">/战绩</code>）均支持免 @ 且可省略开头{' '}
                  <code className="at-bot-inline-code">/</code>；若想和星枢自由聊天或联网问答，直接{' '}
                  <code className="at-bot-inline-code">@星枢</code> 对话即可。
                </p>
                <div className="at-bot-callout is-rose">
                  <strong>安全提示：</strong> 请只在 <code className="at-bot-inline-code">趴登录</code>{' '}
                  提供的官方 HTTPS 授权页内输入手机号、验证码或扫码，切勿将任何验证码、密码或登录令牌发送到 QQ 群聊。
                </div>
              </section>
            </>
          ) : activeSection === 'overview' ? (
            /* ---------- OVERVIEW / ALL CATEGORIES TABLE ---------- */
            <>
              <header className="at-bot-hero-head">
                <div className="at-bot-hero-title-row">
                  <div className="at-bot-hero-icon is-cobalt">
                    <LayoutGrid size={21} />
                  </div>
                  <h1>指令总览</h1>
                </div>
                <p className="at-bot-hero-lead">
                  第一次使用星枢？先看{' '}
                  <button
                    type="button"
                    style={{ border: 'none', background: 'none', padding: 0, color: 'var(--at-rose)', fontWeight: 700, cursor: 'pointer' }}
                    onClick={() => selectSection('start')}
                  >
                    快速开始
                  </button>{' '}
                  发出第一条指令，再按下方分类挑选你需要的功能。点击分类名称进入详解，或直接点击右侧指令胶囊一键复制。
                </p>
              </header>

              <section id="overview-table" className="at-bot-section">
                <h2>按分类查找功能</h2>
                <div className="at-bot-table-wrap">
                  <table className="at-bot-table">
                    <thead>
                      <tr>
                        <th>分类</th>
                        <th>可以做什么</th>
                        <th>常用入口指令</th>
                      </tr>
                    </thead>
                    <tbody>
                      {BOT_CATEGORIES.map((cat) => {
                        const cKey = `ov-${cat.id}`;
                        return (
                          <tr key={cat.id}>
                            <td>
                              <button
                                type="button"
                                className="at-bot-table-cat-btn"
                                onClick={() => selectSection(cat.id)}
                                data-cursor="action"
                              >
                                {CATEGORY_ICONS[cat.id]}
                                <span>{cat.navTitle}</span>
                              </button>
                            </td>
                            <td>{cat.subtitle}</td>
                            <td>
                              <button
                                type="button"
                                className={`at-bot-example-btn ${copiedKey === cKey ? 'is-copied' : ''}`}
                                onClick={() => handleCopy(cKey, cat.menuCommand)}
                                title={`点击复制 ${cat.menuCommand}`}
                                data-cursor="action"
                              >
                                <span>{cat.menuCommand}</span>
                                {copiedKey === cKey ? <Check size={12} /> : <Copy size={11} style={{ opacity: 0.6 }} />}
                              </button>
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
                <p>
                  在 QQ 聊天里随时发送 <code className="at-bot-inline-code">/帮助</code> 或{' '}
                  <code className="at-bot-inline-code">趴帮助</code> 可呼出交互式蓝字菜单，点蓝字即可自动填入指令并修改参数发送。
                </p>
              </section>

              <section id="overview-auth" className="at-bot-section">
                <h2>三类指令权限说明</h2>
                <div className="at-bot-steps">
                  <div className="at-bot-step">
                    <span className="at-bot-badge is-public" style={{ marginTop: 2 }}>免登录</span>
                    <div className="at-bot-step-content">
                      <strong>零门槛直接用</strong>
                      <span>图鉴、焚决黑话、排行榜、公会搜索、模组工坊搜索、观战码看房、随机车队与猜角色等均无需绑定或登录。</span>
                    </div>
                  </div>
                  <div className="at-bot-step">
                    <span className="at-bot-badge is-uid" style={{ marginTop: 2 }}>绑 UID 可用</span>
                    <div className="at-bot-step-content">
                      <strong>发一次「uid你的数字UID」即可解锁</strong>
                      <span>公开战绩、单局复盘、实时手牌/筹码/数据、信誉验人、双排开黑、个人/群周报与车队发车，全程无需登录账号。</span>
                    </div>
                  </div>
                  <div className="at-bot-step">
                    <span className="at-bot-badge is-login" style={{ marginTop: 2 }}>需趴登录</span>
                    <div className="at-bot-step-content">
                      <strong>通过「趴登录」一次性安全授权解锁</strong>
                      <span>全量角色/地图胜场、好友列表、全角色收集进度、离线打 10 次吉星小镇、离线扫每日星币商店与云端自动托管。</span>
                    </div>
                  </div>
                </div>
              </section>

              <section id="overview-syntax" className="at-bot-section">
                <h2>指令参数与黑话怎么写？</h2>
                <div className="at-bot-callout">
                  • <strong>省略斜杠</strong>：大多数指令开头的 <code className="at-bot-inline-code">/</code> 均可省略（如 <code className="at-bot-inline-code">战绩</code> 等同 <code className="at-bot-inline-code">/战绩</code>）。<br />
                  • <strong>空格分隔参数</strong>：如 <code className="at-bot-inline-code">趴战绩 0</code>、<code className="at-bot-inline-code">趴开车 森秋 疯狂</code>、<code className="at-bot-inline-code">趴焚决 美刀</code>。<br />
                  • <strong>支持外号黑话</strong>：排行、图鉴与焚决全面兼容角色外号（例如「垃圾桶」「打炮女」「老板娘」「太刀」「0」「奶牛猫」）。
                </div>
              </section>
            </>
          ) : activeSection === 'faq' ? (
            /* ---------- FAQ SECTION ---------- */
            <>
              <header className="at-bot-hero-head">
                <div className="at-bot-hero-title-row">
                  <div className="at-bot-hero-icon is-mint">
                    <HelpCircle size={21} />
                  </div>
                  <h1>常见问题 FAQ</h1>
                </div>
                <p className="at-bot-hero-lead">
                  汇总星枢 QQ Bot 在群内免 @、登录授权安全、手机端渠道绑定与指令写法中最常遇到的 6 个问题。
                </p>
              </header>

              <div className="at-bot-faq-list">
                {BOT_FAQS.map((f) => (
                  <article key={f.id} id={f.id} className="at-bot-faq-card">
                    <h3>{f.question}</h3>
                    <p>{renderInlineCode(f.answer)}</p>
                    {f.bullets && (
                      <ul>
                        {f.bullets.map((b, i) => (
                          <li key={i}>{renderInlineCode(b)}</li>
                        ))}
                      </ul>
                    )}
                  </article>
                ))}
              </div>
            </>
          ) : activeSection === 'feedback' ? (
            <BotFeedbackSection onCountChange={setFeedbackCount} />
          ) : activeCategory ? (
            /* ---------- SPECIFIC CATEGORY DETAIL ---------- */
            <>
              <header className="at-bot-hero-head">
                <div className="at-bot-hero-title-row">
                  <div className={`at-bot-hero-icon ${activeCategory.accent === 'cobalt' ? 'is-cobalt' : activeCategory.accent === 'mint' ? 'is-mint' : ''}`}>
                    {CATEGORY_ICONS[activeCategory.id] || <Bot size={21} />}
                  </div>
                  <h1>{activeCategory.title}</h1>
                </div>
                <p className="at-bot-hero-lead">{activeCategory.subtitle}</p>
              </header>

              <div className="at-bot-cmd-list">
                {activeCategory.commands.map((item) => renderCommandCard(item))}
              </div>
            </>
          ) : null}

          {/* Prev / Next Pager */}
          {!searchQuery && (
            <div className="at-bot-pager">
              {prevSection ? (
                <button
                  type="button"
                  className="at-bot-pager-btn"
                  onClick={() => selectSection(prevSection.id)}
                  data-cursor="action"
                >
                  <span>← 上一节</span>
                  <strong>{prevSection.label}</strong>
                </button>
              ) : (
                <div />
              )}
              {nextSection ? (
                <button
                  type="button"
                  className="at-bot-pager-btn is-next"
                  onClick={() => selectSection(nextSection.id)}
                  data-cursor="action"
                >
                  <span>下一节 →</span>
                  <strong>{nextSection.label}</strong>
                </button>
              ) : (
                <div />
              )}
            </div>
          )}
        </main>

        {/* ================= RIGHT TOC RAIL ("此页内容") ================= */}
        <aside className="at-bot-toc" aria-label="此页内容">
          <div className="at-bot-toc-title">
            <ListTree size={14} />
            <span>此页内容</span>
          </div>
          <div className="at-bot-toc-list">
            {tocEntries.map((entry, idx) => {
              const isAct = activeAnchor ? activeAnchor === entry.id : idx === 0;
              return (
                <button
                  key={entry.id}
                  type="button"
                  className={`at-bot-toc-link ${isAct ? 'is-active' : ''}`}
                  title={entry.label}
                  onClick={() => scrollToAnchor(entry.id)}
                >
                  {entry.label}
                </button>
              );
            })}
          </div>
        </aside>
      </div>
    </div>
  );
};
