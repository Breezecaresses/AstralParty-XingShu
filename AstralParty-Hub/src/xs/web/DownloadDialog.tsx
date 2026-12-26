import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Mark } from '../launcher/Glyph';
import { PAGE_GLYPHS } from '../launcher/glyphPaths';
import { Dialog } from './Dialog';
import { leftWithin, onPhone, openInLauncher, type Installable } from './install';
import { ANDROID_RELEASES, DESKTOP_RELEASES, useReleases } from './releases';
import { SHAPES, Shape } from './shapes';
import { useZh } from './shell';

/** 启动器没有打开：说明怎么办，可以再试一次。打开了就把窗口收起来。 */
function Missed({ mod, onOpened }: { mod: Installable; onOpened: () => void }) {
  const zh = useZh();
  const [state, setState] = useState<'ready' | 'busy' | 'failed'>('ready');
  const alive = useRef(false);
  const opened = useRef(onOpened);
  useLayoutEffect(() => {
    opened.current = onOpened;
  });

  // 启动器打开得慢，也可能这个窗口刚弹出来它才到：再听几秒，听到了就收起窗口。
  // 已经在窗口里点过、按过键的就不听了：他多半正照着说明做，切出去开一次启动器，回来还要点“重试”。
  useEffect(() => {
    alive.current = true;
    const stop = new AbortController();
    const { signal } = stop;
    const used = () => stop.abort();
    document.addEventListener('pointerdown', used, { signal });
    document.addEventListener('keydown', used, { signal });
    void leftWithin(7000, signal).then((left) => {
      if (left) opened.current();
    });
    return () => {
      alive.current = false;
      stop.abort();
    };
  }, []);

  const retry = async () => {
    if (state === 'busy') return;
    setState('busy');
    const left = await openInLauncher(mod);
    if (!alive.current) return;
    if (left) opened.current();
    else setState('failed');
  };

  return (
    <div className="xsw-get-missed">
      <p>
        <strong role="status">{state === 'failed' && (zh ? '还是没有打开。' : 'It still did not open. ')}</strong>
        {zh ? '已经安装了启动器：请先打开一次启动器，再点“重试”，并在浏览器弹出询问时选择“打开”。需要 0.3.0 或更新的版本。' : 'Already have it? Start the launcher once, then try again and choose “Open” when the browser asks. Version 0.3.0 or newer is needed.'}
      </p>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-busy={state === 'busy' || undefined} onClick={() => void retry()}>
        {state === 'busy' ? (zh ? '正在打开启动器…' : 'Opening…') : zh ? '重试' : 'Try again'}
      </button>
    </div>
  );
}

/**
 * 下载启动器。电脑和手机各一格，正在用的那种设备排在前面。
 * missed：刚才点了“在启动器里安装”，但启动器没有打开。
 */
export function DownloadDialog({ missed = null, onClose }: { missed?: Installable | null; onClose: () => void }) {
  const zh = useZh();
  const { desktopTag, androidTag, core, links } = useReleases();
  const coreName = core.runtimeVersion.replace(/^1\.0\.0-android-/, '');

  const desktop = (
    <section key="desktop" className="xsw-get" aria-labelledby="xsw-get-pc">
      <span className="xsw-get-face"><Shape paths={SHAPES.computer} /></span>
      <h3 id="xsw-get-pc" className="xs-serif">{zh ? 'Windows 电脑' : 'Windows PC'}</h3>
      <p>
        {zh
          ? '支持 Steam 国服、TapTap、B 站、WeGame 四个渠道，也可以连接手机，为手机上的游戏安装模组。'
          : 'For the Steam CN, TapTap, Bilibili and WeGame versions. Can also connect to a phone and install mods there.'}
      </p>
      <a className="xs-btn xs-btn--primary" href={links.setup} target="_blank" rel="noreferrer">
        <Shape paths={SHAPES.download} />
        {zh ? '下载安装包' : 'Download the installer'}
        <small>{desktopTag}</small>
      </a>
      <div className="xsw-get-more">
        <a href={links.zip} target="_blank" rel="noreferrer">{zh ? '免安装压缩包' : 'Portable .zip'}</a>
        <a href={DESKTOP_RELEASES} target="_blank" rel="noreferrer">GitHub <Mark name="out" /></a>
      </div>
    </section>
  );

  const android = (
    <section key="android" className="xsw-get" aria-labelledby="xsw-get-phone">
      <span className="xsw-get-face"><Shape paths={PAGE_GLYPHS.phone} /></span>
      <h3 id="xsw-get-phone" className="xs-serif">{zh ? '安卓手机' : 'Android phone'}</h3>
      <p>
        {zh
          ? '支持无线调试、Shizuku 和 Root 三种方式。无线调试有图文指引，照着做即可。'
          : 'Works through wireless debugging, Shizuku or Root. An illustrated guide walks you through wireless debugging.'}
      </p>
      <a className="xs-btn xs-btn--primary" href={links.apk} target="_blank" rel="noreferrer">
        <Shape paths={SHAPES.download} />
        {zh ? '下载安装包' : 'Download the APK'}
        <small>{androidTag}</small>
      </a>
      <div className="xsw-get-more">
        <a href={ANDROID_RELEASES} target="_blank" rel="noreferrer">GitHub <Mark name="out" /></a>
      </div>
    </section>
  );

  return (
    <Dialog
      wide
      title={missed ? (zh ? '启动器没有打开' : 'The launcher did not open') : zh ? '下载星枢启动器' : 'Get the XingShu launcher'}
      lead={
        missed
          ? zh
            ? `“${missed.name}”要在星枢启动器里${missed.turnsOn ? '开启' : '安装'}。还没有启动器的话，先在这里下载。`
            : `“${missed.name}” is ${missed.turnsOn ? 'turned on in' : 'installed from'} the XingShu launcher. If you do not have it yet, get it here first.`
          : zh
            ? '模组在启动器里安装、启用和停用，之后从启动器启动游戏。'
            : 'Install mods and switch them on and off in the launcher, then start the game from it.'
      }
      onClose={onClose}
    >
      {missed && <Missed mod={missed} onOpened={onClose} />}
      <div className="xsw-gets">{onPhone() ? [android, desktop] : [desktop, android]}</div>
      <details className="xsw-get-core">
        <summary><Mark name="go" />{zh ? '手机上下载插件文件太慢，或者手机不能联网' : 'The plugin file downloads too slowly on the phone, or the phone is offline'}</summary>
        <p>
          {zh
            ? `先在这里下载插件文件 candidate.__data（${coreName}，适配游戏 ${core.gameVersion}、资源 ${core.resourceVersion}），传到手机上，再打开星枢安卓启动器，在“模组 → 手动替换插件文件”中选中它。原文件会自动备份，随时可以还原。`
            : `Download the plugin file candidate.__data here (${coreName}, for game ${core.gameVersion}, resources ${core.resourceVersion}) and copy it to the phone. Then open the XingShu Android launcher and pick it under Mods → Replace the plugin file manually. The original is backed up automatically and can be restored at any time.`}
        </p>
        <a className="xs-btn xs-btn--outline" href={core.url} download="candidate.__data" target="_blank" rel="noreferrer">
          {zh ? '下载插件文件' : 'Download the plugin file'}
        </a>
      </details>
    </Dialog>
  );
}
