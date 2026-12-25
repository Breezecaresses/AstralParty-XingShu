import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { getStartupAnimEnabled } from '../../../pages/launcher/launcherTheme';
import { resolveScheme } from '../../scheme';
import '../../tokens.css';
import './splash.css';

/** 标志亮出来多久以后开始淡出、多久以后算放完。和旧的启动动画同一个节奏。 */
const DISSOLVE_MS = 900;
const COMPLETE_MS = 1220;

function isZh(): boolean {
  try {
    const saved = localStorage.getItem('ui.locale');
    if (saved === 'zh-CN') return true;
    if (saved === 'en-US') return false;
    return navigator.language.toLowerCase().startsWith('zh');
  } catch {
    return true;
  }
}

/**
 * 启动时闪一下的标志：一个深色小方块，里面一颗黄色的四角星。
 * floating 是单独的透明小窗口；overlay 是盖在主窗口上（设置里点“再放一次”时用）。
 * 点一下、按空格或 Esc 可以跳过。
 */
export function StartupSplash({
  active,
  mode = 'floating',
  onReveal,
  onComplete,
  onSkip,
}: {
  active: boolean;
  mode?: 'floating' | 'overlay';
  onReveal?: () => void;
  onComplete: () => void;
  onSkip: () => void;
}) {
  const [leaving, setLeaving] = useState(false);
  const finished = useRef(false);

  useEffect(() => {
    if (!active) return;
    finished.current = false;
    setLeaving(false);
    const dissolve = window.setTimeout(() => {
      setLeaving(true);
      onReveal?.();
    }, DISSOLVE_MS);
    const complete = window.setTimeout(() => {
      if (finished.current) return;
      finished.current = true;
      onComplete();
    }, COMPLETE_MS);
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== 'Escape' && event.key !== ' ') return;
      event.preventDefault();
      if (finished.current) return;
      finished.current = true;
      onSkip();
    };
    window.addEventListener('keydown', onKey, true);
    return () => {
      window.clearTimeout(dissolve);
      window.clearTimeout(complete);
      window.removeEventListener('keydown', onKey, true);
    };
  }, [active, onReveal, onComplete, onSkip]);

  if (!active) return null;

  return (
    <div
      className={`xs-splash is-${mode}${leaving ? ' is-leaving' : ''}`}
      role="status"
      aria-live="polite"
      aria-label={isZh() ? '星枢正在打开' : 'XingShu is opening'}
      onClick={() => {
        if (finished.current) return;
        finished.current = true;
        onSkip();
      }}
    >
      <span className="xs-splash-mark" aria-hidden="true">
        <svg viewBox="0 0 24 24" width="64" height="64">
          <path d="M12 2l2.6 7.4L22 12l-7.4 2.6L12 22l-2.6-7.4L2 12l7.4-2.6z" fill="currentColor" />
        </svg>
      </span>
    </div>
  );
}

/** 启动画面自己的小窗口（index.html?window=splash）。关了启动动画或系统要求少动效时直接跳过。 */
export function SplashWindow() {
  const replay = new URLSearchParams(window.location.search).get('replay') === '1';
  const skip = !replay && (!getStartupAnimEnabled() || Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches));
  const finished = useRef(false);
  const finish = useCallback(() => {
    if (finished.current) return;
    finished.current = true;
    invoke('finish_splash_and_show_main').catch(() => {});
  }, []);

  useEffect(() => {
    if (skip) finish();
  }, [skip, finish]);

  if (skip) return null;
  return (
    <div className="xs-root xs-splash-window" data-xs-scheme={resolveScheme()}>
      <StartupSplash active mode="floating" onComplete={finish} onSkip={finish} />
    </div>
  );
}
