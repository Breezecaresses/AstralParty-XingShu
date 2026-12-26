import { useState, type ReactNode } from 'react';
import { Mark } from '../../launcher/Glyph';
import { copyText } from '../copyText';
import { installableOf, onApple, onPhone } from '../install';
import { InstallButton } from '../InstallButton';
import type { WebMod } from '../mods/webMod';
import { useShell, useZh } from '../shell';
import { DownloadButton, DownloadSaid, toFile } from './DownloadButton';
import { planOf, type Packs } from './packages';
import type { Patch } from './useModDetail';
import { sizeOf } from './when';

/** 这一页的地址，不带问号后面的东西。 */
export const cleanAddress = () => window.location.origin + window.location.pathname;

export function CopyLink({ className = '', label }: { className?: string; label?: string }) {
  const zh = useZh();
  const [done, setDone] = useState<boolean | null>(null);
  return (
    <button
      type="button"
      className={`xs-btn ${className}`}
      onClick={() => {
        void copyText(cleanAddress()).then((ok) => {
          setDone(ok);
          window.setTimeout(() => setDone(null), 2000);
        });
      }}
    >
      {done === null ? (label ?? (zh ? '复制链接' : 'Copy link')) : done ? (zh ? '已复制' : 'Copied') : zh ? '没有复制上' : 'Could not copy'}
    </button>
  );
}

/**
 * 安装和下载的按钮。每种设备、每种模组该做什么，在 packages.ts 的 planOf 里定。
 * 后面跟着收藏（save）、复制链接，和作者自己的入口（children）。
 */
export function CardActs({ mod, packs, full, patch, onPick, save, children }: { mod: WebMod; packs: Packs; full: boolean; patch: Patch; onPick: () => void; save: ReactNode; children?: ReactNode }) {
  const zh = useZh();
  const { openDownload } = useShell();
  const { item, official } = mod;
  const phone = onPhone();
  // “复制链接”是主要的按钮时，后面就不再放一个。
  const quietly = (copy = true) => <div className="xsd-quiet">{save}{copy && <CopyLink className="xs-btn--quiet" />}{children}</div>;
  if (onApple()) {
    return (
      <div className="xsd-acts">
        <CopyLink className="xs-btn--primary" />
        {quietly(false)}
        <p className="xsd-hint">{zh ? '星枢目前只支持 Windows 电脑和安卓手机，请用其中一种设备打开这一页。' : 'XingShu runs on Windows PCs and Android phones. Open this page on one of them.'}</p>
      </div>
    );
  }

  const installable = installableOf(item, mod.name);
  const install = installable && <InstallButton mod={installable} />;

  // 文件清单还没读到：能不能装清单里就知道，先放上，位置留好。
  if (!full && !official) {
    return (
      <div className="xsd-acts">
        {!phone && install}
        <button type="button" className="xs-btn xs-btn--outline" disabled>{zh ? '下载文件' : 'Download'}</button>
        {quietly()}
      </div>
    );
  }

  const plan = planOf(item, packs, { official, installable: Boolean(installable), phone });
  const launcher = (style: string) => <button type="button" className={`xs-btn ${style}`} onClick={openDownload}>{phone ? (zh ? '下载安卓启动器' : 'Get the Android launcher') : zh ? '下载启动器' : 'Get the launcher'}</button>;
  const file = plan.file && toFile(mod, plan.file.entry, phone ? 'phone' : 'pc', patch);
  const size = sizeOf(plan.file?.entry.sizeBytes);
  const quiet = plan.install || phone ? 'xs-btn--outline' : 'xs-btn--primary';
  return (
    <div className="xsd-acts">
      {plan.install && install}
      {phone && (plan.note === 'official' || plan.file || plan.pick) && launcher('xs-btn--primary')}
      {official && !phone && launcher('xs-btn--outline')}
      {file && (
        <DownloadButton file={file} className={quiet}>
          {phone ? (zh ? '下载手机版文件' : 'Download for Android') : zh ? '下载文件' : 'Download'}
          {size && <small>{size}</small>}
        </DownloadButton>
      )}
      {(plan.pick || plan.note === 'only-phone') && (
        <button type="button" className={`xs-btn ${quiet}`} onClick={onPick}>{zh ? '挑选文件下载' : 'Choose a file'}<Mark name="down" /></button>
      )}
      {plan.away && <a className="xs-btn xs-btn--primary" href={plan.away} target="_blank" rel="noreferrer">{zh ? '前往作者的下载页' : 'Go to the author’s page'}<Mark name="out" /></a>}
      {plan.note === 'only-pc' && <CopyLink className="xs-btn--primary" />}
      {quietly(plan.note !== 'only-pc')}
      {file && <DownloadSaid keys={[file.key]} />}
      {plan.note && (
        <p className="xsd-hint">
          {plan.note === 'official' && (zh ? '已经有启动器的话，在“模组”页里打开它。' : 'Already have it? Turn this mod on from the Mods page.')}
          {plan.note === 'only-pc' && (zh ? '这个模组只有电脑版。用电脑打开这一页，就能安装。' : 'This mod is for PC only. Open this page on a PC to install it.')}
          {plan.note === 'only-phone' && (zh ? '这个模组只有安卓版。' : 'This mod is for Android only.')}
          {plan.note === 'nothing' && (zh ? '作者还没有上传文件。' : 'The author has not uploaded a file yet.')}
        </p>
      )}
      {phone && !plan.note && !plan.away && <p className="xsd-hint">{zh ? '已经有启动器的话，在“模组”页的工坊里搜索名字就能安装。' : 'Already have the launcher? Search for this mod in its Workshop.'}</p>}
    </div>
  );
}
