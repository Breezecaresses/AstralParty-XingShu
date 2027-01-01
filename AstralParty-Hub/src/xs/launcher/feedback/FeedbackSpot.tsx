import { Component, lazy, Suspense, useEffect, useRef, useState, type ReactNode } from 'react';
import { useTranslation } from '../../../i18n';
import { openExternalUrl } from '../../../shared/runtime';
import { useAskReplies, useReplyNews } from '../../feedback/useReplyNews';
import { WEB_BASE_URL } from '../useHomeStats';
import { feedbackDesk, useCatShown, useFeedbackDesk } from './feedbackDesk';
import './feedbackSpot.css';

const DeskBody = lazy(() => import('./DeskBody'));

/** 小猫在每一页上都有。它出了错只少了它，不能让整个启动器变成出错的样子。 */
class Quiet extends Component<{ instead?: ReactNode; children: ReactNode }, { broken: boolean }> {
  state = { broken: false };
  static getDerivedStateFromError = () => ({ broken: true });
  render() {
    return this.state.broken ? this.props.instead ?? null : this.props.children;
  }
}

/** 面板里出了错时画的。 */
function Broken({ zh }: { zh: boolean }) {
  return (
    <div className="xs-spot-broken" role="alert">
      <p>{zh ? '面板没有打开。请重新启动星枢后再试，也可以在网页上写。' : 'This panel could not open. Restart XingShu and try again, or use the website.'}</p>
      <button type="button" className="xs-btn xs-btn--primary xs-btn--sm" onClick={() => void openExternalUrl(`${WEB_BASE_URL}/feedback`)}>{zh ? '在网页上打开' : 'Open on the web'}</button>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={feedbackDesk.close}>{zh ? '关闭' : 'Close'}</button>
    </div>
  );
}

/** 小猫：一个长了耳朵的对话框。眼睛会眨，鼠标移过来就冒出来。 */
function Cat() {
  return (
    <svg className="xs-kitty" viewBox="0 0 64 60" aria-hidden="true">
      <path
        className="xs-kitty-body"
        d="M9 24V7.2c0-2 2.3-3.1 3.9-1.8L23.4 14h17.2L51.1 5.4c1.6-1.3 3.9-.2 3.9 1.8V24c3 2.6 4.5 6 4.5 10.3 0 9.7-8 15.2-18.3 15.2H29l-8.6 7.2c-1.3 1-3.2.1-3.2-1.5v-6.6C9.3 46.8 4.5 41.6 4.5 34.3 4.5 30 6 26.6 9 24Z"
      />
      <path className="xs-kitty-ear" d="M14 12.5V20l5.5-3.200zM50 12.500V20l-5.5-3.200z" />
      <g className="xs-kitty-eyes">
        <rect x="19.5" y="25" width="6" height="9" rx="3" />
        <rect x="38.5" y="25" width="6" height="9" rx="3" />
      </g>
      <path className="xs-kitty-mouth" d="M28 36.500c1 1.8 3.2 1.8 4 0 .8 1.8 3 1.8 4 0" />
      <path className="xs-kitty-cheek" d="M13.5 35h3a2 2 0 0 1 0 4h-3a2 2 0 0 1 0-4zM47.5 35h3a2 2 0 0 1 0 4h-3a2 2 0 0 1 0-4z" />
    </svg>
  );
}

/**
 * 右下角趴着的小猫，点一下就能写反馈、许愿、看进展，和网页上的是同一份。
 * 有启动栏时趴在启动栏上面，没有时趴在窗口底边；面板开着时坐到面板上。
 */
export const FeedbackSpot = () => <Quiet><Spot /></Quiet>;

function Spot() {
  const zh = useTranslation().locale === 'zh-CN';
  const { open, seed } = useFeedbackDesk();
  useAskReplies();
  const { feedback, wishes } = useReplyNews();
  const news = Boolean(feedback || wishes);
  const [kept] = useCatShown();
  // 设置里关掉了小猫的，有新进展时也出来说一声；看过了、焦点也不在它身上了，再收起来。
  const [called, setCalled] = useState(false);
  const shown = kept || news || called;
  const cat = useRef<HTMLButtonElement>(null);
  const card = useRef<HTMLDivElement>(null);
  // 每次打开都从头来，不接着上一次停在的那一步。
  const [round, setRound] = useState(0);
  const [was, setWas] = useState({ open, seed });
  if (was.open !== open || was.seed !== seed) {
    setWas({ open, seed });
    if (open) setRound(round + 1);
  }

  // 面板里的东西正拿着焦点时关掉，焦点回到打开它的地方；已经不在了就回到小猫。
  const opener = useRef<HTMLElement | null>(null);
  useEffect(() => {
    if (!open) return undefined;
    const now = document.activeElement;
    opener.current = now instanceof HTMLElement && now !== document.body && !card.current?.contains(now) ? now : cat.current;
    const box = card.current;
    return () => {
      const at = document.activeElement;
      if (at && at !== document.body && !box?.contains(at)) return;
      (opener.current?.isConnected ? opener.current : cat.current)?.focus({ preventScroll: true });
    };
  }, [open]);

  useEffect(() => {
    if (news) setCalled(true);
    if (news || open) return undefined;
    const timer = window.setTimeout(() => { if (document.activeElement !== cat.current) setCalled(false); });
    return () => window.clearTimeout(timer);
  }, [news, open]);

  const name = zh ? '反馈与许愿' : 'Feedback and wishes';
  const said = feedback === 'reply' ? (zh ? '官方回复了你的反馈' : 'Your report has a reply')
    : wishes === 'reply' ? (zh ? '官方回复了你许的愿' : 'Your wish has a reply')
      : feedback ? (zh ? '你的反馈有新进展' : 'News on your report')
        : wishes ? (zh ? '你许的愿有新进展' : 'News on your wish')
          : zh ? '有问题或想法，告诉我' : 'A problem or an idea? Tell me';
  return (
    <div className="xs-spot" data-open={open || undefined}>
      {shown && <button
        ref={cat}
        type="button"
        className="xs-spot-cat"
        data-news={(news && !open) || undefined}
        aria-label={news ? `${name}，${said}` : name}
        aria-expanded={open}
        onBlur={() => !news && !open && setCalled(false)}
        onClick={() => (open ? feedbackDesk.close() : feedbackDesk.open())}
      >
        {!open && <span className="xs-spot-say" aria-hidden="true">{said}</span>}
        <span className="xs-spot-peek"><Cat /></span>
        {news && !open && <i className="xs-spot-dot" aria-hidden="true" />}
      </button>}
      {open && (
        <div ref={card} className="xs-spot-card" role="dialog" aria-label={name}>
          <Quiet key={round} instead={<Broken zh={zh} />}>
            <Suspense fallback={null}>
              <DeskBody seed={seed} onClose={feedbackDesk.close} />
            </Suspense>
          </Quiet>
        </div>
      )}
    </div>
  );
}
