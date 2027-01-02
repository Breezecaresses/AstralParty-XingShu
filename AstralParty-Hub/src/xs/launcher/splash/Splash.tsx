import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { getStartupAnimEnabled } from '../../../pages/launcher/launcherTheme';
import { paintSplash } from './paint';
import { LEAVE_MS, PLAY_MS, WINDOW } from './scene';
import './splash.css';

function isZhLocale(): boolean {
  try {
    const saved = typeof localStorage !== 'undefined' ? localStorage.getItem('ui.locale') : null;
    if (saved === 'zh-CN') return true;
    if (saved === 'en-US') return false;
    return typeof navigator !== 'undefined' && navigator.language.toLowerCase().startsWith('zh');
  } catch {
    return true;
  }
}

export interface StartupSplashProps {
  active: boolean;
  mode?: 'floating' | 'overlay';
  onReveal?: () => void;
  onComplete: () => void;
  onSkip: () => void;
}

/** 小窗口一直没有画出来时，到这个时间就不等了。 */
const GIVE_UP_MS = 3000;

/** 启动动画：像在游戏里选角色，停在恋身上，也就是星枢的标志。点击、按 Esc 或空格跳过。 */
export function StartupSplash({
  active,
  mode = 'floating',
  onReveal,
  onComplete,
  onSkip,
}: StartupSplashProps) {
  const zh = isZhLocale();
  const [leaving, setLeaving] = useState(false);
  const canvas = useRef<HTMLCanvasElement>(null);
  const finishedRef = useRef(false);

  useEffect(() => {
    if (!active) return;
    finishedRef.current = false;
    setLeaving(false);
    const finish = (then: () => void) => {
      if (finishedRef.current) return;
      finishedRef.current = true;
      then();
    };

    // 从真正画出第一帧开始算时间，窗口出来得慢也不会少看一段。
    let frame = 0;
    let started = 0;
    const timers = [
      window.setTimeout(() => {
        // 在主窗口里播的，界面要等这一句才露出来。
        if (!finishedRef.current) onReveal?.();
        finish(onComplete);
      }, GIVE_UP_MS),
    ];
    const draw = (now: number) => {
      if (!started) {
        started = now;
        window.clearTimeout(timers[0]);
        timers.push(
          window.setTimeout(() => {
            setLeaving(true);
            onReveal?.();
          }, PLAY_MS),
          window.setTimeout(() => finish(onComplete), PLAY_MS + LEAVE_MS),
        );
      }
      const t = Math.min(now - started, PLAY_MS);
      const sheet = canvas.current;
      const ctx = sheet?.getContext('2d');
      if (sheet && ctx) {
        const scale = window.devicePixelRatio || 1;
        const side = Math.round(WINDOW * scale);
        if (sheet.width !== side) {
          sheet.width = side;
          sheet.height = side;
        }
        paintSplash(ctx, t, scale);
      }
      if (t < PLAY_MS) frame = window.requestAnimationFrame(draw);
    };
    frame = window.requestAnimationFrame(draw);

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' || event.key === ' ') {
        event.preventDefault();
        finish(onSkip);
      }
    };

    window.addEventListener('keydown', onKeyDown, true);
    return () => {
      window.cancelAnimationFrame(frame);
      timers.forEach((timer) => window.clearTimeout(timer));
      window.removeEventListener('keydown', onKeyDown, true);
    };
  }, [active, onReveal, onComplete, onSkip]);

  if (!active) return null;

  const triggerSkip = () => {
    if (finishedRef.current) return;
    finishedRef.current = true;
    onSkip();
  };

  return (
    <div
      className={`xs-splash ${mode === 'floating' ? 'is-floating' : 'is-overlay'}${leaving ? ' is-leaving' : ''}`}
      role="status"
      aria-live="polite"
      aria-label={zh ? '星枢启动器正在启动' : 'XingShu Launcher starting'}
      onClick={triggerSkip}
    >
      <canvas ref={canvas} style={{ width: WINDOW, height: WINDOW }} aria-hidden="true" />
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
  return <StartupSplash active mode="floating" onComplete={finish} onSkip={finish} />;
}
