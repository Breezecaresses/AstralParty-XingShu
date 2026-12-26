import { useEffect, useRef, useState } from 'react';
import { openPlatformAuthModal, usePlatformAccount } from '../../../shared/platformAccountClient';
import { Mark } from '../../launcher/Glyph';
import { isSaved, moveInto, save, unsave } from '../mods/saved';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { whyNot } from '../whyNot';
import './save.css';

/** 菜单里的一项：放进哪个收藏夹。 */
function Into({ name, on, onPick }: { name: string; on: boolean; onPick: () => void }) {
  return <button type="button" className="xs-menu-item" aria-pressed={on} {...useOnce(onPick)}><i>{on && <Mark name="check" />}</i><span>{name}</span></button>;
}

/**
 * 收藏。没有建过收藏夹时点一下就收藏；建过的话，挑放进哪几个。
 * onTrouble：没有成功时告诉外面，由外面写出来。清单右边的这个按钮随时会换成别的模组的，写在它下面会跟着不见。
 */
export function SaveButton({ modId, className = '', onTrouble }: { modId: string; className?: string; onTrouble?: (why: string) => void }) {
  const zh = useZh();
  const { user, follows, bookmarks, collections, authModalMode } = usePlatformAccount();
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState('');
  const [error, setOwn] = useState('');
  const setError = onTrouble ?? setOwn;
  const box = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  /** 没有登录时点了“收藏”，正在登录。 */
  const wanted = useRef(false);
  const saved = isSaved({ follows, bookmarks }, modId);
  /** 只放进了收藏夹的，也算收藏着：按钮上照样写“已收藏”。 */
  const kept = saved || collections.some(({ modIds }) => modIds.includes(modId));

  useEffect(() => {
    if (!open) return undefined;
    const away = (event: Event) => {
      if (event instanceof KeyboardEvent) {
        if (event.key !== 'Escape') return;
        button.current?.focus();
      } else if (box.current?.contains(event.target as Node)) return;
      setOpen(false);
    };
    for (const name of ['pointerdown', 'focusin', 'keydown']) document.addEventListener(name, away);
    return () => {
      for (const name of ['pointerdown', 'focusin', 'keydown']) document.removeEventListener(name, away);
    };
  }, [open]);

  const run = async (key: string, task: () => Promise<unknown>) => {
    if (busy) return;
    setBusy(key);
    setError('');
    try {
      await task();
    } catch (reason) {
      setError(whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.'));
    } finally {
      setBusy('');
    }
  };
  const toggle = () => run('mark', () => (saved ? unsave(modId) : save(modId)));

  // 登录好了就接着收藏，不用再点一次；窗口关掉了、没有登录，就当没有点过。
  useEffect(() => {
    if (!wanted.current || authModalMode) return;
    wanted.current = false;
    if (!user || saved) return;
    if (collections.length) setOpen(true);
    else void run('mark', () => save(modId));
    // 只看登录窗口什么时候关上。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [authModalMode]);

  const once = useOnce(() => {
    setError('');
    if (!user) {
      openPlatformAuthModal('login');
      wanted.current = true;
    } else if (collections.length) setOpen(!open);
    else void toggle();
  });

  const trouble = error && <p className="xsw-error" role="alert">{error}</p>;
  return (
    <div ref={box} className="xsd-save">
      <button
        ref={button}
        type="button"
        className={`xs-btn xs-btn--quiet ${className}`}
        aria-pressed={user && !collections.length ? saved : undefined}
        aria-expanded={collections.length ? open : undefined}
        aria-busy={Boolean(busy) || undefined}
        {...once}
      >
        {kept && <Mark name="check" />}
        {kept ? (zh ? '已收藏' : 'Saved') : zh ? '收藏' : 'Save'}
      </button>
      {open && (
        <div className="xs-pop">
          {trouble}
          <Into name={zh ? '我的收藏' : 'My saved mods'} on={saved} onPick={() => void toggle()} />
          {collections.map(({ id, name, modIds }) => {
            const inside = modIds.includes(modId);
            return <Into key={id} name={name} on={inside} onPick={() => void run(id, () => moveInto(id, modId, !inside))} />;
          })}
        </div>
      )}
      {!open && trouble}
    </div>
  );
}
