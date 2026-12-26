import { useState } from 'react';
import type { Installable } from './install';
import { useShell, useZh } from './shell';

/**
 * “在启动器里安装”。没有文件要装的（原版立绘那一个）写“在启动器里开启”。
 * 点下去到启动器打开有两三秒，这段时间按钮说明在等什么。short：地方窄，英文写短的。
 */
export function InstallButton({ mod, className = '', short = false }: { mod: Installable; className?: string; short?: boolean }) {
  const zh = useZh();
  const { install } = useShell();
  const [busy, setBusy] = useState(false);
  const text = mod.turnsOn
    ? zh ? '在启动器里开启' : short ? 'Turn on' : 'Turn on in launcher'
    : zh ? '在启动器里安装' : short ? 'Install' : 'Install in launcher';
  return (
    <button
      type="button"
      className={`xs-btn xs-btn--primary ${className}`}
      aria-busy={busy || undefined}
      onClick={() => {
        if (busy) return;
        setBusy(true);
        void install(mod).finally(() => setBusy(false));
      }}
    >
      {busy ? (zh ? '正在打开启动器…' : 'Opening…') : text}
    </button>
  );
}
