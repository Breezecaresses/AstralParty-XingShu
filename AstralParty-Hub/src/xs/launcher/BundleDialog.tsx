import { useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { revealItemInDir } from '@tauri-apps/plugin-opener';
import { formatBytes, Swap } from './controls';
import { errorText } from './errorText';
import { BUNDLE_PARTS, type BundlePart } from './help';
import { Groups } from './HelpBlock';
import { modalLayer, useModalKeys } from './modal';

interface Bundle {
  path: string;
  name: string;
  bytes: number;
  /** 一共遮掉了几处。 */
  hidden: number;
  /** “下载”写不进去，存到桌面了。 */
  onDesktop?: boolean;
}

/** 找到了多少，没有的不能勾。 */
type Found = Partial<Record<BundlePart, { files: number; bytes: number }>>;

/** 导出诊断包：先看清楚收什么、遮掉什么，再存到“下载”文件夹。不会自动发给任何人。 */
export function BundleDialog({ zh, installationId, onClose }: { zh: boolean; installationId?: string; onClose: () => void }) {
  const [found, setFound] = useState<Found | null>(null);
  const [off, setOff] = useState<readonly BundlePart[]>([]);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState('');
  const [made, setMade] = useState<Bundle | null>(null);
  const title = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    let gone = false;
    invoke<Found>('diagnostic_bundle_parts', { installationId: installationId ?? null }).then(
      (value) => { if (!gone) setFound(value); },
      // 数不出来不妨碍导出：没有的那几类，包里自然没有。
      () => {},
    );
    return () => { gone = true; };
  }, [installationId]);

  // 做好以后换成另一段话，焦点跟过去，读屏软件会念出来。
  useEffect(() => { title.current?.focus({ preventScroll: true }); }, [made]);

  useModalKeys(true, (event) => {
    if (event.key !== 'Escape' || busy) return;
    event.preventDefault();
    onClose();
  });

  const missing = (id: BundlePart) => Boolean(found && !found[id]?.files);
  const parts = BUNDLE_PARTS.map(({ id }) => id).filter((id) => !off.includes(id) && !missing(id));
  const words = zh ? ['导出', '正在导出…'] : ['Export', 'Exporting…'];
  const pack = async () => {
    if (busy) return;
    setBusy(true);
    setFailed('');
    try {
      setMade(await invoke<Bundle>('export_diagnostic_bundle', { installationId: installationId ?? null, parts }));
    } catch (error) {
      setFailed(errorText(error, zh));
    } finally {
      setBusy(false);
    }
  };

  const reveal = async (path: string) => {
    setFailed('');
    try {
      await revealItemInDir(path);
    } catch (error) {
      setFailed(zh ? `未能打开文件夹：${errorText(error, zh)}` : `Could not open the folder: ${errorText(error, zh)}`);
    }
  };

  return (
    <div className="xs-dialog-backdrop" ref={modalLayer} onMouseDown={(event) => { if (event.target === event.currentTarget && !busy) onClose(); }}>
      <div className="xs-card xs-dialog xs-help-bundle" role="dialog" aria-modal="true" aria-labelledby="xs-bundle-title">
        <div className="xs-dialog-text">
          <h2 className="xs-h-page" id="xs-bundle-title" ref={title} tabIndex={-1}>
            {made ? (zh ? '诊断包已存好。' : 'The bundle is ready.') : zh ? '导出诊断包' : 'Export a diagnostic bundle'}
          </h2>
          <p className="xs-muted">
            {made
              ? zh
                ? `${made.onDesktop ? '在桌面上' : '在“下载”文件夹里'}。请把它发到 QQ 群，再说一句出了什么问题。`
                : `It is ${made.onDesktop ? 'on your desktop' : 'in your Downloads folder'}. Send it to a QQ group and say what went wrong.`
              : zh ? '只存在这台电脑上，不会自动发出去。版本、渠道和检查结果一定会带上，其余的可以自己选。' : 'It stays on this computer; nothing is sent. Versions and check results are always included, the rest is up to you.'}
          </p>
        </div>

        {made ? (
          <>
            <p className="xs-help-file">
              <strong>{made.name}</strong>
              <span>{formatBytes(made.bytes)}{zh ? `，遮掉了 ${made.hidden} 处` : `, ${made.hidden} spots hidden`}</span>
            </p>
            <Groups zh={zh} />
          </>
        ) : (
          <>
            <div className="xs-help-parts" role="group" aria-label={zh ? '要带上的记录' : 'What to include'}>
              {BUNDLE_PARTS.map((part) => (
                <label className="xs-check" key={part.id}>
                  <input
                    type="checkbox"
                    checked={!off.includes(part.id) && !missing(part.id)}
                    disabled={busy || missing(part.id)}
                    onChange={(event) => setOff(event.target.checked ? off.filter((id) => id !== part.id) : [...off, part.id])}
                  />
                  <span>
                    <strong>{zh ? part.zh : part.en}</strong>
                    <span>{missing(part.id) ? (zh ? '这台电脑上没有找到。' : 'None found on this computer.') : zh ? part.noteZh : part.noteEn}</span>
                  </span>
                  <em>{found?.[part.id]?.files ? formatBytes(found[part.id]!.bytes) : ''}</em>
                </label>
              ))}
            </div>
            <p className="xs-help-safe">
              {zh
                ? '会先遮掉：登录凭证、昵称、玩家编号、房间号、观战码、回放编号、手机序列号、电脑用户名。不收：聊天内容、截图、回放文件、账号文件。游戏所在文件夹的名字会保留。'
                : 'Hidden first: sign-in secrets, names, player and room numbers, spectate and replay codes, phone serials, your Windows user name. Never included: chat, screenshots, replays, account files. The name of the folder the game is in stays.'}
            </p>
          </>
        )}

        <div className="xs-help-foot">
          {failed && <p className="xs-setp-bad" role="alert">{failed}</p>}
          <div className="xs-dialog-foot">
            <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={busy || undefined} onClick={() => { if (!busy) onClose(); }}>
              {made ? (zh ? '完成' : 'Done') : zh ? '取消' : 'Cancel'}
            </button>
            {made ? (
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => void reveal(made.path)}>
                {zh ? '在文件夹中显示' : 'Show in folder'}
              </button>
            ) : (
              <button type="button" className="xs-btn xs-btn--primary" aria-busy={busy || undefined} aria-disabled={busy || undefined} onClick={() => void pack()}>
                <Swap words={words} now={words[busy ? 1 : 0]} />
              </button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
