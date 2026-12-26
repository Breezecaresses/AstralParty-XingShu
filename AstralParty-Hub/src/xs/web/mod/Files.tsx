import { useState } from 'react';
import { Mark } from '../../launcher/Glyph';
import { copyText } from '../copyText';
import { onApple, onPhone } from '../install';
import type { WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { DownloadButton, DownloadSaid, keyOf, toFile } from './DownloadButton';
import { awayOf, channelName, fits, inHouse, PC_CHANNELS, type Device, type Pack, type PackFile, type Packs } from './packages';
import type { Patch } from './useModDetail';
import { Prose } from './ProseView';
import { dayOf, sizeOf } from './when';

const deviceName = (device: Device, zh: boolean) => (device === 'pc' ? (zh ? '电脑' : 'PC') : device === 'phone' ? (zh ? '安卓手机' : 'Android') : zh ? '电脑和安卓手机' : 'PC and Android');

const names = (channels: readonly string[], zh: boolean) => channels.map((code) => channelName(code, zh)).join(zh ? '、' : ', ');
const everyPc = (file: PackFile) => PC_CHANNELS.every((code) => file.channels.includes(code));

function CopyHash({ hash }: { hash: string }) {
  const zh = useZh();
  const [done, setDone] = useState<boolean | null>(null);
  const said = done === null ? '' : done ? (zh ? '已复制' : 'Copied') : zh ? '没有复制上' : 'Could not copy';
  return (
    <button
      type="button"
      className="xsd-hash"
      title={hash}
      aria-label={said || (zh ? '复制 SHA-256 校验值' : 'Copy the SHA-256')}
      onClick={() => {
        void copyText(hash).then((ok) => {
          setDone(ok);
          window.setTimeout(() => setDone(null), 2000);
        });
      }}
    >
      <span>SHA-256</span>
      <code>{said || `${hash.slice(0, 10)}…${hash.slice(-6)}`}</code>
    </button>
  );
}

/** 一种内容一行。四个渠道各有一份的，一个渠道一个按钮；都能用的只有一个“下载”。 */
function PackRow({ mod, pack, patch, old = false }: { mod: WebMod; pack: Pack; patch: Patch; old?: boolean }) {
  const zh = useZh();
  const [open, setOpen] = useState(false);
  const title = pack.name || (zh ? `${pack.version} 版` : `Version ${pack.version}`);
  const [first] = pack.files;
  const many = pack.files.length > 1;
  // 只适配其中几个渠道的，写出来。
  const only = !many && pack.device !== 'phone' && first.channels.length > 0 && !everyPc(first) ? names(first.channels, zh) : '';
  const size = Math.max(...pack.files.map(({ entry }) => entry.sizeBytes));
  const meta = [
    pack.name ? pack.version : '',
    pack.kind === 'optional' ? (zh ? '可以不装' : 'optional') : pack.kind === 'beta' ? (zh ? '测试版' : 'beta') : '',
    only && (zh ? `只适配 ${only}` : `${only} only`),
    pack.date && dayOf(pack.date, zh),
    sizeOf(size),
  ].filter(Boolean).join(zh ? '，' : ', ');
  const notes = pack.files.reduce((best, { entry }) => ((entry.notes?.length ?? 0) > best.length ? (entry.notes ?? '') : best), '');
  const id = `xsd-pack-${pack.id}`.replace(/[^\w-]+/gu, '-');
  return (
    <li className="xsd-pack">
      <button type="button" className="xsd-pack-main" aria-expanded={open} aria-controls={id} onClick={() => setOpen(!open)}>
        <strong>{title}<Mark name="down" /></strong>
        {pack.note && !old && <span>{pack.note}</span>}
        <small>{meta}</small>
      </button>
      <div className="xsd-pack-get">
        {pack.files.map(({ entry, channels }) => {
          const channel = many ? names(channels, zh) : '';
          const which = zh ? `${title}${channel && `（${channel}）`}` : `${title}${channel && ` (${channel})`}`;
          const away = awayOf(entry);
          // 文件放在别的网站上，只能到那边去下载。
          return away ? (
            <a key={keyOf(mod, entry)} className="xs-btn xs-btn--outline" href={away} target="_blank" rel="noreferrer nofollow ugc" aria-label={zh ? `前往下载页：${which}` : `Download page: ${which}`}>
              {channel || (zh ? '前往下载页' : 'Download page')}<Mark name="out" />
            </a>
          ) : (
            <DownloadButton key={keyOf(mod, entry)} file={toFile(mod, entry, pack.device, patch)} className="xs-btn--outline" name={which} label={zh ? `下载${which}` : `Download ${which}`}>
              {channel || (zh ? '下载' : 'Download')}
            </DownloadButton>
          );
        })}
      </div>
      <DownloadSaid keys={pack.files.map(({ entry }) => keyOf(mod, entry))} />
      {open && (
        <div className="xsd-pack-more" id={id}>
          {notes && <Prose text={notes} />}
          <ul>
            {pack.files.map(({ entry, channels }) => (
              <li key={keyOf(mod, entry)}>
                <code>{entry.fileName}</code>
                <span>
                  {[many ? names(channels, zh) : '', sizeOf(entry.sizeBytes), entry.gameVersion && (zh ? `适配游戏 ${entry.gameVersion}` : `game ${entry.gameVersion}`), entry.downloads ? (zh ? `${entry.downloads.toLocaleString()} 次下载` : `${entry.downloads.toLocaleString()} downloads`) : '']
                    .filter(Boolean).join(zh ? '，' : ', ')}
                </span>
                {entry.sha256 && <CopyHash hash={entry.sha256} />}
              </li>
            ))}
          </ul>
        </div>
      )}
    </li>
  );
}

/** “下载文件”：先放这台设备用得上的。旧版本收在最后。 */
export function Files({ mod, packs, patch }: { mod: WebMod; packs: Packs; patch: Patch }) {
  const zh = useZh();
  const phone = onPhone();
  const devices: Device[] = phone ? ['phone', 'both', 'pc'] : ['pc', 'both', 'phone'];
  // 最后那句怎么安装，只在有这台设备用得上、又能从这里下载的文件时才写。
  const here = packs.now.filter((pack) => fits(pack, phone) && pack.files.some(({ entry }) => inHouse(entry)));
  const usable = !onApple() && here.length > 0;
  return (
    <section id="files" className="xsd-part" aria-labelledby="xsd-files">
      <h2 id="xsd-files" className="xs-serif" tabIndex={-1}>{zh ? '下载文件' : 'Files'}</h2>
      {devices.map((device) => {
        const mine = packs.now.filter((pack) => pack.device === device);
        if (!mine.length) return null;
        return (
          <div key={device} className="xsd-device">
            <h3>{deviceName(device, zh)}</h3>
            <ul>{mine.map((pack) => <PackRow key={pack.id} mod={mod} pack={pack} patch={patch} />)}</ul>
          </div>
        );
      })}
      {packs.older.length > 0 && (
        <details className="xsd-older">
          <summary>{zh ? `以前的版本，${packs.older.length} 个` : `${packs.older.length} older version${packs.older.length === 1 ? '' : 's'}`}<Mark name="down" /></summary>
          {devices.map((device) => {
            const mine = packs.older.filter((pack) => pack.device === device);
            return mine.length > 0 && (
              <div key={device} className="xsd-device">
                <h3>{deviceName(device, zh)}</h3>
                <ul>{mine.map((pack) => <PackRow key={pack.id} mod={mod} pack={pack} patch={patch} old />)}</ul>
              </div>
            );
          })}
        </details>
      )}
      {usable && (
        <p className="xsd-fine">
          {phone
            ? zh ? '下载后，在安卓启动器的“模组”页点“导入本地包”，选择这个文件。' : 'After downloading, open Mods in the Android launcher and import the file.'
            : zh ? '下载后不用解压，把文件拖进星枢启动器的窗口就能安装。' : 'No need to unzip: drag the file into the XingShu launcher window to install it.'}
          {/* 启动器里一个模组只有一份：不说清楚，会以为几份能一起装上。 */}
          {!phone && here.length > 1 && (zh ? '在启动器里直接安装时，同一个模组只保留一份：从“其他版本”中选择另一份，会替换现在的。想同时使用几份，请下载后拖进去。' : ' Installed straight from the launcher, a mod keeps one file at a time: picking another under “Other versions” replaces it. To use several at once, download them and drag them in.')}
        </p>
      )}
    </section>
  );
}
