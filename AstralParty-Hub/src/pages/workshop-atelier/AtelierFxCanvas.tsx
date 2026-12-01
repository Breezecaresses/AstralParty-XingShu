import React, { useEffect, useRef } from 'react';

export type AtelierThemeMode = 'light' | 'twilight';

interface AtelierFxCanvasProps {
  theme: AtelierThemeMode;
  enabled: boolean;
}

interface PaletteSpec {
  blobs: [string, string, string];
  auroraColors: [string, string];
  grid: string;
  gridGlow: string;
  star: string;
  starHot: string;
  constellation: string;
  pointerLink: string;
  astroArc: string;
  meteor: string;
  trail: string;
  ripple: string;
  dustColors: string[];
}

const PALETTES: Record<AtelierThemeMode, PaletteSpec> = {
  light: {
    blobs: [
      'rgba(200, 45, 92, 0.12)',
      'rgba(45, 82, 184, 0.11)',
      'rgba(21, 143, 104, 0.08)',
    ],
    auroraColors: [
      'rgba(200, 45, 92, 0.075)',
      'rgba(45, 82, 184, 0.07)',
    ],
    grid: 'rgba(17, 24, 39, 0.055)',
    gridGlow: 'rgba(45, 82, 184, 0.25)',
    star: 'rgba(45, 82, 184, 0.40)',
    starHot: 'rgba(200, 45, 92, 0.72)',
    constellation: 'rgba(45, 82, 184, 0.12)',
    pointerLink: 'rgba(200, 45, 92, 0.22)',
    astroArc: 'rgba(17, 24, 39, 0.05)',
    meteor: 'rgba(45, 82, 184, 0.54)',
    trail: 'rgba(45, 82, 184, 0.20)',
    ripple: 'rgba(200, 45, 92, ',
    dustColors: ['#C82D5C', '#2D52B8', '#B97812', '#158F68'],
  },
  twilight: {
    blobs: [
      'rgba(240, 93, 136, 0.16)',
      'rgba(125, 158, 255, 0.15)',
      'rgba(61, 198, 153, 0.09)',
    ],
    auroraColors: [
      'rgba(240, 93, 136, 0.10)',
      'rgba(125, 158, 255, 0.10)',
    ],
    grid: 'rgba(226, 232, 240, 0.055)',
    gridGlow: 'rgba(125, 158, 255, 0.34)',
    star: 'rgba(166, 178, 202, 0.48)',
    starHot: 'rgba(240, 93, 136, 0.85)',
    constellation: 'rgba(125, 158, 255, 0.16)',
    pointerLink: 'rgba(240, 93, 136, 0.28)',
    astroArc: 'rgba(226, 232, 240, 0.05)',
    meteor: 'rgba(232, 180, 76, 0.78)',
    trail: 'rgba(240, 93, 136, 0.26)',
    ripple: 'rgba(240, 93, 136, ',
    dustColors: ['#F05D88', '#7D9EFF', '#E8B44C', '#3DC699'],
  },
};

function makeGlowSprite(colorStr: string): HTMLCanvasElement {
  const c = document.createElement('canvas');
  c.width = 256;
  c.height = 256;
  const gctx = c.getContext('2d');
  if (gctx) {
    const grad = gctx.createRadialGradient(128, 128, 4, 128, 128, 128);
    grad.addColorStop(0, colorStr);
    grad.addColorStop(0.45, colorStr.replace(/[\d.]+\)$/, '0.05)'));
    grad.addColorStop(1, 'rgba(0,0,0,0)');
    gctx.fillStyle = grad;
    gctx.fillRect(0, 0, 256, 256);
  }
  return c;
}

/** Vertically & horizontally feathered soft aurora veil sprite (no hard stripes). */
function makeAuroraVeilSprite(colorStr: string): HTMLCanvasElement {
  const c = document.createElement('canvas');
  c.width = 512;
  c.height = 256;
  const ctx = c.getContext('2d');
  if (ctx) {
    const gV = ctx.createLinearGradient(0, 0, 0, 256);
    gV.addColorStop(0, 'rgba(0,0,0,0)');
    gV.addColorStop(0.28, colorStr.replace(/[\d.]+\)$/, '0.03)'));
    gV.addColorStop(0.5, colorStr);
    gV.addColorStop(0.72, colorStr.replace(/[\d.]+\)$/, '0.03)'));
    gV.addColorStop(1, 'rgba(0,0,0,0)');
    ctx.fillStyle = gV;
    ctx.fillRect(0, 0, 512, 256);

    ctx.globalCompositeOperation = 'destination-in';
    const gH = ctx.createLinearGradient(0, 0, 512, 0);
    gH.addColorStop(0, 'rgba(0,0,0,0)');
    gH.addColorStop(0.2, 'rgba(0,0,0,1)');
    gH.addColorStop(0.8, 'rgba(0,0,0,1)');
    gH.addColorStop(1, 'rgba(0,0,0,0)');
    ctx.fillStyle = gH;
    ctx.fillRect(0, 0, 512, 256);
  }
  return c;
}

export const AtelierFxCanvas: React.FC<AtelierFxCanvasProps> = ({ theme, enabled }) => {
  const bgRef = useRef<HTMLCanvasElement | null>(null);
  const fxRef = useRef<HTMLCanvasElement | null>(null);
  const dotRef = useRef<HTMLDivElement | null>(null);
  const ringRef = useRef<HTMLDivElement | null>(null);

  const themeRef = useRef<AtelierThemeMode>(theme);
  const enabledRef = useRef<boolean>(enabled);
  const restartRef = useRef<(() => void) | null>(null);
  themeRef.current = theme;
  enabledRef.current = enabled;

  useEffect(() => {
    const bgCanvas = bgRef.current;
    const fxCanvas = fxRef.current;
    if (!bgCanvas || !fxCanvas) return;
    const bgCtx = bgCanvas.getContext('2d');
    const fxCtx = fxCanvas.getContext('2d');
    if (!bgCtx || !fxCtx) return;

    const reducedMotion =
      typeof window !== 'undefined' &&
      Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches);
    const finePointer =
      typeof window !== 'undefined' &&
      Boolean(window.matchMedia?.('(pointer: fine)').matches);

    const syncCursorClass = () => {
      const customOn = enabledRef.current && !reducedMotion && finePointer;
      document.documentElement.classList.toggle('atelier-custom-cursor', customOn);
    };
    syncCursorClass();

    const spriteCache: Partial<Record<AtelierThemeMode, { blobs: HTMLCanvasElement[]; veils: HTMLCanvasElement[] }>> = {};
    const getSprites = (tKey: AtelierThemeMode) => {
      if (!spriteCache[tKey]) {
        const pal = PALETTES[tKey];
        spriteCache[tKey] = {
          blobs: pal.blobs.map(makeGlowSprite),
          veils: pal.auroraColors.map(makeAuroraVeilSprite),
        };
      }
      return spriteCache[tKey]!;
    };

    let viewW = window.innerWidth;
    let viewH = window.innerHeight;
    let rafId = 0;

    const pointer = {
      x: viewW * 0.5,
      y: viewH * 0.35,
      tx: viewW * 0.5,
      ty: viewH * 0.35,
      rx: viewW * 0.5,
      ry: viewH * 0.35,
      active: false,
    };

    const stars = Array.from({ length: 42 }, () => ({
      x: Math.random() * viewW,
      y: Math.random() * viewH,
      vx: (Math.random() - 0.5) * 0.24,
      vy: (Math.random() - 0.5) * 0.22,
      r: 1.1 + Math.random() * 1.9,
      phase: Math.random() * Math.PI * 2,
      kind: Math.random() > 0.78 ? 1 : 0,
    }));

    const meteors: Array<{ x: number; y: number; vx: number; vy: number; len: number; life: number }> = [];
    let nextMeteorAt = 1.6;

    const trailPoints: Array<{ x: number; y: number; t: number }> = [];
    const fxStars: Array<{
      x: number; y: number; vx: number; vy: number; size: number; alpha: number; decay: number; rot: number; vRot: number; color: string;
    }> = [];
    const ripples: Array<{ x: number; y: number; r: number; maxR: number; alpha: number }> = [];
    let lastDustX = -999;
    let lastDustY = -999;

    const spawnStar = (x: number, y: number, burst: boolean) => {
      if (!enabledRef.current || reducedMotion) return;
      const pal = PALETTES[themeRef.current];
      const color = pal.dustColors[(Math.random() * pal.dustColors.length) | 0];
      const angle = Math.random() * Math.PI * 2;
      const speed = burst ? 1.4 + Math.random() * 2.5 : 0.25 + Math.random() * 0.85;
      fxStars.push({
        x,
        y,
        vx: Math.cos(angle) * speed,
        vy: Math.sin(angle) * speed - (burst ? 0.45 : 0.18),
        size: burst ? 4.2 + Math.random() * 4.2 : 3.0 + Math.random() * 2.8,
        alpha: burst ? 0.9 : 0.62,
        decay: burst ? 0.026 : 0.021,
        rot: Math.random() * Math.PI,
        vRot: (Math.random() - 0.5) * 0.08,
        color,
      });
      if (fxStars.length > 64) fxStars.shift();
    };

    const drawFourPointStar = (
      ctx: CanvasRenderingContext2D,
      x: number,
      y: number,
      r: number,
      rot: number,
      color: string,
      alpha: number,
    ) => {
      ctx.save();
      ctx.globalAlpha = alpha;
      ctx.translate(x, y);
      ctx.rotate(rot);
      ctx.fillStyle = color;
      ctx.beginPath();
      const inner = r * 0.30;
      for (let i = 0; i < 4; i++) {
        const a = (i * Math.PI) / 2;
        const na = a + Math.PI / 4;
        if (i === 0) ctx.moveTo(Math.cos(a) * r, Math.sin(a) * r);
        else ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r);
        ctx.lineTo(Math.cos(na) * inner, Math.sin(na) * inner);
      }
      ctx.closePath();
      ctx.fill();
      ctx.restore();
    };

    const resize = () => {
      viewW = window.innerWidth;
      viewH = window.innerHeight;
      const bgDpr = Math.min(window.devicePixelRatio || 1, 1.35);
      const fxDpr = Math.min(window.devicePixelRatio || 1, 1.5);

      bgCanvas.width = Math.floor(viewW * bgDpr);
      bgCanvas.height = Math.floor(viewH * bgDpr);
      bgCtx.setTransform(bgDpr, 0, 0, bgDpr, 0, 0);

      fxCanvas.width = Math.floor(viewW * fxDpr);
      fxCanvas.height = Math.floor(viewH * fxDpr);
      fxCtx.setTransform(fxDpr, 0, 0, fxDpr, 0, 0);

      stars.forEach((s) => {
        if (s.x > viewW) s.x = Math.random() * viewW;
        if (s.y > viewH) s.y = Math.random() * viewH;
      });
    };

    const renderBackground = (t: number) => {
      bgCtx.clearRect(0, 0, viewW, viewH);
      if (!enabledRef.current) return;

      const pal = PALETTES[themeRef.current];
      const { blobs, veils } = getSprites(themeRef.current);
      const pxShift = pointer.active ? (pointer.rx / Math.max(viewW, 1) - 0.5) * 30 : 0;
      const pyShift = pointer.active ? (pointer.ry / Math.max(viewH, 1) - 0.5) * 22 : 0;

      const blobSpecs = [
        { s: blobs[0], x: viewW * 0.16 + Math.sin(t * 0.18) * 60 + pxShift * 0.7, y: viewH * 0.22 + Math.cos(t * 0.14) * 45 + pyShift * 0.7, r: Math.max(viewW, viewH) * 0.62 },
        { s: blobs[1], x: viewW * 0.82 + Math.cos(t * 0.15) * 65 - pxShift * 0.85, y: viewH * 0.28 + Math.sin(t * 0.20) * 50 - pyShift * 0.6, r: Math.max(viewW, viewH) * 0.66 },
        { s: blobs[2], x: viewW * 0.52 + Math.sin(t * 0.13 + 1.8) * 75, y: viewH * 0.84 + Math.cos(t * 0.16) * 40, r: Math.max(viewW, viewH) * 0.56 },
      ];
      for (let i = 0; i < blobSpecs.length; i++) {
        const b = blobSpecs[i];
        bgCtx.drawImage(b.s, b.x - b.r, b.y - b.r, b.r * 2, b.r * 2);
      }

      // Soft feathered aurora mist veils (zero hard stripes)
      bgCtx.save();
      bgCtx.translate(viewW * 0.5 + Math.sin(t * 0.14) * 60, viewH * 0.28 + pyShift * 0.35);
      bgCtx.rotate(-0.06 + Math.sin(t * 0.11) * 0.03);
      bgCtx.drawImage(veils[0], -viewW * 0.68, -140, viewW * 1.36, 280);
      bgCtx.restore();

      bgCtx.save();
      bgCtx.translate(viewW * 0.52 + Math.cos(t * 0.12) * 55, viewH * 0.68 - pyShift * 0.25);
      bgCtx.rotate(0.05 + Math.cos(t * 0.10) * 0.025);
      bgCtx.drawImage(veils[1], -viewW * 0.66, -150, viewW * 1.32, 300);
      bgCtx.restore();

      // Tabletop grid dots
      const spacing = 48;
      const cols = Math.ceil(viewW / spacing) + 1;
      const rows = Math.ceil(viewH / spacing) + 1;
      bgCtx.fillStyle = pal.grid;
      bgCtx.beginPath();
      for (let c = 0; c < cols; c++) {
        const x = c * spacing;
        for (let r = 0; r < rows; r++) {
          const y = r * spacing;
          if (!pointer.active || Math.hypot(x - pointer.rx, y - pointer.ry) >= 170) {
            bgCtx.rect(x - 0.9, y - 0.9, 1.8, 1.8);
          }
        }
      }
      bgCtx.fill();

      if (pointer.active) {
        bgCtx.fillStyle = pal.gridGlow;
        for (let c = 0; c < cols; c++) {
          const x = c * spacing;
          if (Math.abs(x - pointer.rx) > 175) continue;
          for (let r = 0; r < rows; r++) {
            const y = r * spacing;
            const d = Math.hypot(x - pointer.rx, y - pointer.ry);
            if (d < 170) {
              const s = 1 + (1 - d / 170) * 1.85;
              bgCtx.beginPath();
              bgCtx.arc(x, y, s, 0, Math.PI * 2);
              bgCtx.fill();
            }
          }
        }
      }

      // Astrolabe arcs
      bgCtx.save();
      const cx = viewW * 0.72 + pxShift * 0.35;
      const cy = viewH * 0.36 + pyShift * 0.35;
      bgCtx.strokeStyle = pal.astroArc;
      bgCtx.lineWidth = 1;
      bgCtx.beginPath();
      bgCtx.arc(cx, cy, Math.min(viewW, viewH) * 0.34, t * 0.04, t * 0.04 + Math.PI * 0.85);
      bgCtx.stroke();
      bgCtx.setLineDash([4, 9]);
      bgCtx.beginPath();
      bgCtx.arc(cx, cy, Math.min(viewW, viewH) * 0.45, -t * 0.025 + 1.1, -t * 0.025 + 3.8);
      bgCtx.stroke();
      bgCtx.restore();

      // Constellation stars
      for (let i = 0; i < stars.length; i++) {
        const s = stars[i];
        if (!reducedMotion) {
          s.x += s.vx;
          s.y += s.vy;
          if (s.x < -10) s.x = viewW + 10;
          if (s.x > viewW + 10) s.x = -10;
          if (s.y < -10) s.y = viewH + 10;
          if (s.y > viewH + 10) s.y = -10;
        }
      }

      bgCtx.save();
      bgCtx.lineWidth = 0.9;
      bgCtx.strokeStyle = pal.constellation;
      for (let i = 0; i < stars.length; i++) {
        const a = stars[i];
        for (let j = i + 1; j < stars.length; j++) {
          const b = stars[j];
          const dx = a.x - b.x;
          const dy = a.y - b.y;
          if (Math.abs(dx) > 130 || Math.abs(dy) > 130) continue;
          const dist = Math.hypot(dx, dy);
          if (dist < 130) {
            bgCtx.globalAlpha = (1 - dist / 130) * 0.78;
            bgCtx.beginPath();
            bgCtx.moveTo(a.x, a.y);
            bgCtx.lineTo(b.x, b.y);
            bgCtx.stroke();
          }
        }
      }
      if (pointer.active) {
        bgCtx.strokeStyle = pal.pointerLink;
        bgCtx.lineWidth = 1.05;
        for (let i = 0; i < stars.length; i++) {
          const s = stars[i];
          const d = Math.hypot(s.x - pointer.rx, s.y - pointer.ry);
          if (d < 195) {
            bgCtx.globalAlpha = (1 - d / 195) * 0.84;
            bgCtx.beginPath();
            bgCtx.moveTo(pointer.rx, pointer.ry);
            bgCtx.lineTo(s.x, s.y);
            bgCtx.stroke();
          }
        }
      }
      bgCtx.restore();

      for (let i = 0; i < stars.length; i++) {
        const s = stars[i];
        const tw = 0.45 + 0.55 * Math.sin(t * 1.45 + s.phase);
        const nearPtr = pointer.active && Math.hypot(s.x - pointer.rx, s.y - pointer.ry) < 185;
        if (s.kind === 1 || nearPtr) {
          drawFourPointStar(bgCtx, s.x, s.y, nearPtr ? s.r * 2.6 : s.r * 2.0, t * 0.25 + s.phase, nearPtr ? pal.starHot : pal.star, tw);
        } else {
          bgCtx.save();
          bgCtx.globalAlpha = tw * 0.85;
          bgCtx.fillStyle = pal.star;
          bgCtx.beginPath();
          bgCtx.arc(s.x, s.y, s.r, 0, Math.PI * 2);
          bgCtx.fill();
          bgCtx.restore();
        }
      }

      // Shooting stars
      if (!reducedMotion && t >= nextMeteorAt) {
        const fromRight = Math.random() > 0.3;
        const startX = fromRight ? viewW * (0.45 + Math.random() * 0.55) : viewW * (0.1 + Math.random() * 0.4);
        const startY = -20 + Math.random() * (viewH * 0.28);
        const angle = fromRight ? Math.PI * (0.72 + Math.random() * 0.08) : Math.PI * (0.22 + Math.random() * 0.08);
        const speed = 11 + Math.random() * 5;
        meteors.push({ x: startX, y: startY, vx: Math.cos(angle) * speed, vy: Math.sin(angle) * speed, len: 95 + Math.random() * 65, life: 1 });
        nextMeteorAt = t + 3.4 + Math.random() * 2.8;
      }
      for (let i = meteors.length - 1; i >= 0; i--) {
        const m = meteors[i];
        m.x += m.vx;
        m.y += m.vy;
        m.life -= 0.018;
        if (m.life <= 0 || m.x < -160 || m.x > viewW + 160 || m.y > viewH + 160) {
          meteors.splice(i, 1);
          continue;
        }
        const mag = Math.hypot(m.vx, m.vy) || 1;
        const tx = m.x - (m.vx / mag) * m.len;
        const ty = m.y - (m.vy / mag) * m.len;
        bgCtx.save();
        bgCtx.globalAlpha = Math.sin(m.life * Math.PI) * 0.9;
        const g = bgCtx.createLinearGradient(m.x, m.y, tx, ty);
        g.addColorStop(0, pal.meteor);
        g.addColorStop(1, 'rgba(255,255,255,0)');
        bgCtx.strokeStyle = g;
        bgCtx.lineWidth = 2.0;
        bgCtx.lineCap = 'round';
        bgCtx.beginPath();
        bgCtx.moveTo(m.x, m.y);
        bgCtx.lineTo(tx, ty);
        bgCtx.stroke();
        drawFourPointStar(bgCtx, m.x, m.y, 4.0, 0, pal.meteor, 0.95);
        bgCtx.restore();
      }
    };

    const renderMouseFx = (nowMs: number) => {
      fxCtx.clearRect(0, 0, viewW, viewH);
      if (!enabledRef.current || reducedMotion) return;

      const pal = PALETTES[themeRef.current];
      const cutoff = nowMs - 220;
      while (trailPoints.length > 0 && trailPoints[0].t < cutoff) trailPoints.shift();
      if (trailPoints.length > 2) {
        fxCtx.save();
        fxCtx.lineCap = 'round';
        fxCtx.lineJoin = 'round';
        for (let i = 1; i < trailPoints.length; i++) {
          const p0 = trailPoints[i - 1];
          const p1 = trailPoints[i];
          const ratio = i / trailPoints.length;
          fxCtx.strokeStyle = pal.trail;
          fxCtx.globalAlpha = ratio * 0.72;
          fxCtx.lineWidth = ratio * 3.4;
          fxCtx.beginPath();
          fxCtx.moveTo(p0.x, p0.y);
          fxCtx.lineTo(p1.x, p1.y);
          fxCtx.stroke();
        }
        fxCtx.restore();
      }

      for (let i = ripples.length - 1; i >= 0; i--) {
        const r = ripples[i];
        r.r += (r.maxR - r.r) * 0.16;
        r.alpha *= 0.91;
        if (r.alpha < 0.02) {
          ripples.splice(i, 1);
          continue;
        }
        fxCtx.strokeStyle = pal.ripple + r.alpha.toFixed(3) + ')';
        fxCtx.lineWidth = 1.4;
        fxCtx.beginPath();
        fxCtx.arc(r.x, r.y, r.r, 0, Math.PI * 2);
        fxCtx.stroke();
      }

      for (let i = fxStars.length - 1; i >= 0; i--) {
        const s = fxStars[i];
        s.x += s.vx;
        s.y += s.vy;
        s.vx *= 0.97;
        s.vy *= 0.97;
        s.rot += s.vRot;
        s.alpha -= s.decay;
        if (s.alpha <= 0.02) {
          fxStars.splice(i, 1);
          continue;
        }
        drawFourPointStar(fxCtx, s.x, s.y, s.size, s.rot, s.color, s.alpha);
      }

      if (pointer.active && dotRef.current && ringRef.current) {
        pointer.rx += (pointer.tx - pointer.rx) * 0.21;
        pointer.ry += (pointer.ty - pointer.ry) * 0.21;
        dotRef.current.style.transform = `translate3d(${pointer.tx.toFixed(1)}px, ${pointer.ty.toFixed(1)}px, 0) rotate(45deg)`;
        ringRef.current.style.transform = `translate3d(${pointer.rx.toFixed(1)}px, ${pointer.ry.toFixed(1)}px, 0)`;
      }
    };

    const tick = (now: number) => {
      renderBackground(now * 0.001);
      renderMouseFx(now);
      if (enabledRef.current && !reducedMotion) {
        rafId = requestAnimationFrame(tick);
      } else {
        rafId = 0;
      }
    };

    restartRef.current = () => {
      cancelAnimationFrame(rafId);
      rafId = 0;
      renderBackground(performance.now() * 0.001);
      if (enabledRef.current && !reducedMotion) {
        rafId = requestAnimationFrame(tick);
      }
    };

    const resolveCursorMode = (target: Element | null, buttons: number) => {
      if (!target || typeof target.closest !== 'function') return 'default';
      if (target.closest('input, textarea')) return 'text';
      if (target.closest('button, a, select, [data-cursor="action"]')) return 'action';
      if (
        target.closest(
          '.mr-emote-popover, .mr-emote-bar, .at-dropdown, .mr-dropdown, .at-modal, .mr-modal, .xp-modal, .xp-modal-backdrop, [data-cursor="default"]'
        )
      ) {
        return 'default';
      }
      if (target.closest('.at-deck-stage, [data-cursor="drag"]')) return 'drag';
      if (buttons) return 'default';
      if (target.closest('.at-mod-card, [data-cursor="card"]')) return 'card';
      return 'default';
    };

    const onPointerMove = (e: PointerEvent) => {
      if (e.pointerType && e.pointerType !== 'mouse' && e.pointerType !== 'pen') return;
      pointer.x = e.clientX;
      pointer.y = e.clientY;
      pointer.tx = e.clientX;
      pointer.ty = e.clientY;
      pointer.active = true;
      document.documentElement.classList.add('atelier-cursor-visible');

      const now = performance.now();
      trailPoints.push({ x: e.clientX, y: e.clientY, t: now });
      if (trailPoints.length > 22) trailPoints.shift();

      if (Math.hypot(e.clientX - lastDustX, e.clientY - lastDustY) > 22) {
        lastDustX = e.clientX;
        lastDustY = e.clientY;
        spawnStar(e.clientX + (Math.random() - 0.5) * 8, e.clientY + (Math.random() - 0.5) * 8, false);
      }

      const ring = ringRef.current;
      const target = e.target as Element | null;
      if (ring) {
        ring.setAttribute('data-state', resolveCursorMode(target, e.buttons || 0));
      }
    };

    const onPointerDown = (e: PointerEvent) => {
      if (e.pointerType && e.pointerType !== 'mouse' && e.pointerType !== 'pen') return;
      const ring = ringRef.current;
      const target = e.target as Element | null;
      if (ring && !(target && target.closest('.at-deck-stage, [data-cursor="drag"]'))) {
        ring.setAttribute('data-state', 'default');
      }
      if (!enabledRef.current || reducedMotion) return;
      ripples.push({ x: e.clientX, y: e.clientY, r: 4, maxR: 48, alpha: 0.45 });
      for (let i = 0; i < 6; i++) spawnStar(e.clientX, e.clientY, true);
    };

    const onPointerUp = (e: PointerEvent | DragEvent) => {
      const ring = ringRef.current;
      if (ring) {
        const elAtPoint = document.elementFromPoint(e.clientX, e.clientY) || (e.target as Element | null);
        ring.setAttribute('data-state', resolveCursorMode(elAtPoint, 0));
      }
    };

    const onDragStart = () => {
      if (ringRef.current) ringRef.current.setAttribute('data-state', 'default');
      pointer.active = false;
      document.documentElement.classList.remove('atelier-cursor-visible');
    };

    const onDragMove = (e: DragEvent) => {
      if (e.clientX === 0 && e.clientY === 0) return;
      pointer.tx = e.clientX;
      pointer.ty = e.clientY;
      pointer.rx = e.clientX;
      pointer.ry = e.clientY;
    };

    const onMouseLeave = () => {
      pointer.active = false;
      if (ringRef.current) ringRef.current.setAttribute('data-state', 'default');
      document.documentElement.classList.remove('atelier-cursor-visible');
    };

    window.addEventListener('resize', resize, { passive: true });
    window.addEventListener('pointermove', onPointerMove, { passive: true });
    window.addEventListener('pointerdown', onPointerDown, { passive: true });
    window.addEventListener('pointerup', onPointerUp, { passive: true });
    window.addEventListener('pointercancel', onMouseLeave, { passive: true });
    window.addEventListener('dragstart', onDragStart, { passive: true });
    window.addEventListener('drag', onDragMove, { passive: true });
    window.addEventListener('dragend', onPointerUp, { passive: true });
    window.addEventListener('blur', onMouseLeave, { passive: true });
    document.addEventListener('mouseleave', onMouseLeave);

    resize();
    renderBackground(0);
    if (enabledRef.current && !reducedMotion) {
      rafId = requestAnimationFrame(tick);
    }

    return () => {
      cancelAnimationFrame(rafId);
      window.removeEventListener('resize', resize);
      window.removeEventListener('pointermove', onPointerMove);
      window.removeEventListener('pointerdown', onPointerDown);
      window.removeEventListener('pointerup', onPointerUp);
      window.removeEventListener('pointercancel', onMouseLeave);
      window.removeEventListener('dragstart', onDragStart);
      window.removeEventListener('drag', onDragMove);
      window.removeEventListener('dragend', onPointerUp);
      window.removeEventListener('blur', onMouseLeave);
      document.removeEventListener('mouseleave', onMouseLeave);
      document.documentElement.classList.remove('atelier-custom-cursor', 'atelier-cursor-visible');
    };
  }, []);

  // Sync dynamic enable/disable without recreating canvas listeners
  useEffect(() => {
    const fine = typeof window !== 'undefined' && Boolean(window.matchMedia?.('(pointer: fine)').matches);
    const reduced = typeof window !== 'undefined' && Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches);
    document.documentElement.classList.toggle('atelier-custom-cursor', enabled && !reduced && fine);
    if (!enabled) {
      document.documentElement.classList.remove('atelier-cursor-visible');
      const bgCtx = bgRef.current?.getContext('2d');
      const fxCtx = fxRef.current?.getContext('2d');
      if (bgCtx && bgRef.current) bgCtx.clearRect(0, 0, bgRef.current.width, bgRef.current.height);
      if (fxCtx && fxRef.current) fxCtx.clearRect(0, 0, fxRef.current.width, fxRef.current.height);
    } else {
      restartRef.current?.();
    }
  }, [enabled, theme]);

  return (
    <>
      <canvas ref={bgRef} className="at-bg-canvas" aria-hidden="true" />
      <canvas ref={fxRef} className="at-fx-canvas" aria-hidden="true" />
      <div ref={dotRef} className="at-cursor-dot" aria-hidden="true" />
      <div ref={ringRef} className="at-cursor-ring" aria-hidden="true" />
    </>
  );
};
