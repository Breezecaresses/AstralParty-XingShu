import { lazy, Suspense, useEffect, useRef, useState } from 'react';
import { useTranslation } from '../../../i18n';
import { feedbackDesk, useCatShown, useFeedbackDesk } from './feedbackDesk';
import { useFeedbackNews } from './useFeedbackNews';
import './feedbackSpot.css';

const FeedbackBody = lazy(() => import('./FeedbackBody'));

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
 * 右下角趴着的小猫，点一下就能写反馈、看反馈，和网页上的问题反馈是同一份。
 * 有启动栏时趴在启动栏上面，没有时趴在窗口底边；面板开着时坐到面板上。
 */
export function FeedbackSpot() {
  const zh = useTranslation().locale === 'zh-CN';
  const { open, seed, news } = useFeedbackDesk();
  useFeedbackNews();
  const [shown] = useCatShown();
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

  const name = zh ? '问题反馈' : 'Report a problem';
  const said = news ? (zh ? '你的反馈有新进展' : 'News on your report') : zh ? '有问题告诉我' : 'Something wrong? Tell me';
  return (
    <div className="xs-spot" data-open={open || undefined}>
      {shown && <button
        ref={cat}
        type="button"
        className="xs-spot-cat"
        data-news={(news && !open) || undefined}
        aria-label={news ? `${name}，${said}` : name}
        aria-expanded={open}
        onClick={() => (open ? feedbackDesk.close() : feedbackDesk.open())}
      >
        {!open && <span className="xs-spot-say" aria-hidden="true">{said}</span>}
        <span className="xs-spot-peek"><Cat /></span>
        {news && !open && <i className="xs-spot-dot" aria-hidden="true" />}
      </button>}
      {open && (
        <div ref={card} className="xs-spot-card" role="dialog" aria-label={name}>
          <Suspense fallback={null}>
            <FeedbackBody key={round} seed={seed} onClose={feedbackDesk.close} />
          </Suspense>
        </div>
      )}
    </div>
  );
}
