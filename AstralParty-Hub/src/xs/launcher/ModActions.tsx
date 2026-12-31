import { useEffect, useRef, type ReactNode } from 'react';
import { Swap } from './controls';
import { useLaunch } from './launchController';
import type { LaunchNote } from './launchNotes';
import { useLasting } from './ModRows';
import { applyingText, BATCH_KEY, CORE_KEY, LOADERS_KEY, useMods, type ModItem, type ModsController } from './modsController';

/**
 * 主页左边点出来的事：星枢插件、更新模组、第一次使用的几步。它们的进度和结果也显示在左边，
 * 其余的（开关、方案）显示在棋盘下面。
 */
export function fromTodos({ progress, pendingKey, notice, mine }: ModsController): boolean {
  if (progress) return [CORE_KEY, LOADERS_KEY, BATCH_KEY].includes(pendingKey) || mine.some((item) => item.key === pendingKey && item.hasUpdate);
  return notice?.about?.key === CORE_KEY || Boolean(notice?.update || notice?.start);
}

/**
 * 正在处理的进度条，和上一次操作的结果（有的带一个补救按钮）。模组清单、方案页和介绍页都用它。
 * 介绍页只讲一个模组，把它从 about 传进来：正在处理的、或者刚处理完的是别的模组时，说清楚是哪一个。
 * brief 用短的那一句；quiet 是这个位置要给别的话，结果只念给读屏软件听。
 */
export function ModsNotices({ about, brief = false, quiet = false }: { about?: ModItem; brief?: boolean; quiet?: boolean }) {
  const mods = useMods();
  const { zh } = mods;
  const busy = Boolean(mods.pendingKey);
  const hold = useLaunch().busy || busy;
  let waiting = '';
  if (about && busy && mods.pendingKey !== about.key) {
    const other = mods.items.find((entry) => entry.key === mods.pendingKey);
    waiting = other
      ? zh ? `正在处理“${other.name}”，完成后即可操作此模组。` : `Working on ${other.name}. You can act on this mod once it finishes.`
      : zh ? '正在处理其他操作，完成后即可操作此模组。' : 'Something else is in progress. You can act on this mod once it finishes.';
  }
  if (mods.progress || waiting) {
    return (
      <p className="xs-mods-progress">
        <span>{waiting || mods.progress?.detail}</span>
        {mods.progress && (
          <span className="xs-mods-progress-bar" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(mods.progress.percent)}>
            <i style={{ width: `${Math.max(2, Math.min(100, mods.progress.percent))}%` }} />
          </span>
        )}
      </p>
    );
  }
  if (!mods.notice) return null;
  const { files, action } = mods.notice;
  const text = (brief && mods.notice.short) || mods.notice.text;
  if (mods.notice.quiet || quiet) {
    return (
      <p className="xs-sr" role="status">
        {text}
      </p>
    );
  }
  // 说的是别的模组，而文字里又没提它的名字时，把名字补在前面。
  const other = about && mods.notice.about && mods.notice.about.key !== about.key && !text.includes(mods.notice.about.name) ? mods.notice.about.name : '';
  const buttons = (
    <>
      {action && (
        <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={hold || undefined} onClick={() => !hold && action.run()}>
          {action.label}
        </button>
      )}
      <button type="button" className="xs-link" onClick={mods.clearNotice}>
        {zh ? '知道了' : 'Dismiss'}
      </button>
    </>
  );
  if (files?.length) {
    return (
      <div className="xs-note xs-conflict">
        <p>
          <span>{text}</span>
          {buttons}
        </p>
        <ul>
          {files.map((file) => (
            <li key={file.path}>
              <span>
                <code>{file.path}</code>
              </span>
              {file.open && (
                <button type="button" className="xs-link" aria-label={zh ? `打开 ${file.path} 的位置` : `Open the location of ${file.path}`} onClick={file.open}>
                  {zh ? '打开位置' : 'Open location'}
                </button>
              )}
            </li>
          ))}
        </ul>
      </div>
    );
  }
  return (
    <p className={mods.notice.kind === 'error' ? 'xs-note' : 'xs-mods-ok'} role={mods.notice.kind === 'error' ? 'alert' : 'status'}>
      <span>{other ? (zh ? `“${other}”：${text}` : `${other}: ${text}`) : text}</span>
      {buttons}
    </p>
  );
}

/**
 * 页面最下面浮着的一条：正在做什么、做完了怎样。模组页、工坊和方案页都用它，不推动上面的内容。
 * 窄窗口时选中的模组也在这里，由 children 传进来。quiet：进度在别处看得到，这里只说结果。
 */
export function Foot({ quiet, children }: { quiet?: boolean; children?: ReactNode }) {
  const mods = useMods();
  const { zh, applying, progress, notice } = mods;
  const working = Boolean(applying || progress) && !quiet;
  // 切一个开关只要几十毫秒，持续了一会儿才说，不闪。
  const shown = useLasting(working, mods.switching || applying ? 400 : 150);
  let say: ReactNode = null;
  if (working) {
    if (shown) {
      say = applying ? (
        <p className="xs-mods-progress">
          {/* 启动栏也写着这一句，读屏软件听那边的就够了。 */}
          <span aria-hidden="true">{applyingText(applying, zh)}</span>
          <span className="xs-mods-progress-bar" role="progressbar" aria-label={zh ? '应用方案的进度' : 'Preset progress'} aria-valuemin={0} aria-valuemax={applying.total} aria-valuenow={applying.done}>
            <i style={{ width: `${Math.max(2, (applying.done / Math.max(1, applying.total)) * 100)}%` }} />
          </span>
        </p>
      ) : (
        <ModsNotices />
      );
    }
  } else if (notice && !notice.quiet) {
    say = <ModsNotices />;
  }
  return (
    <div className="xs-mm-foot">
      <div aria-live="polite">
        {say ? <div className="xs-mm-say">{say}</div> : notice?.quiet && !progress && <ModsNotices />}
      </div>
      {children}
    </div>
  );
}

type NoteAction = Pick<LaunchNote, 'action' | 'words' | 'run' | 'waiting' | 'locked'>;

/** 要处理的事后面那个按钮。正在做的就是它：只换字。别的事在忙、或者现在还不能点：变淡。 */
export function NoteButton({ note, small = false }: { note: NoteAction; small?: boolean }) {
  const mods = useMods();
  const launch = useLaunch();
  const off = Boolean(mods.pendingKey) || launch.busy || note.waiting || note.locked;
  return (
    <button
      type="button"
      className={`xs-btn xs-btn--outline${small ? ' xs-btn--sm' : ''}`}
      aria-disabled={off || undefined}
      aria-busy={note.waiting || undefined}
      onClick={() => !off && note.run()}
    >
      <Swap words={note.words ?? [note.action]} now={note.action} />
    </button>
  );
}

/** 标题下面的一行：启动和星枢插件方面要处理的事，加一个当场能点的按钮。模组页和方案页都用它。 */
export function NoteStrip({ note }: { note: NoteAction & Pick<LaunchNote, 'line'> }) {
  return (
    <p className="xs-note">
      <span>{note.line}</span>
      <NoteButton note={note} small />
    </p>
  );
}

/** 上一次操作的结果只属于做这件事的那一页：离开时收掉，免得跟到别的页面上去。 */
export function useNoticeScope() {
  const { clearNotice } = useMods();
  const clear = useRef(clearNotice);
  clear.current = clearNotice;
  useEffect(() => () => clear.current(), []);
}
