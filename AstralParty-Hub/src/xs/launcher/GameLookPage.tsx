import { useEffect, useRef, useState, type CSSProperties } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { Link, useSearchParams } from 'react-router-dom';
import { isTauriRuntime } from '../../shared/runtime';
import { CardArtLookSection } from './CardArtLookSection';
import { countCardArtChoices } from './cardArtPolicy';
import { Choice, Range, SettingRow, Swap, SwitchRow, formatBytes } from './controls';
import { errorText } from './errorText';
import { EntryGlyph, Mark } from './Glyph';
import { useLaunch } from './launchController';
import { useModsHold } from './ModRows';
import { useMods, type ModItem } from './modsController';
import { notForNow, pausedNote } from './pluginIssue';
import { useCardArt } from './useCardArt';
import { useLobby, type LobbyConfig, type LobbyMedia } from './useLobby';
import { useWindowReturn } from './useWindowReturn';
import './settings.css';
import './look.css';

/**
 * 游戏外观：集中管理「大厅背景」与「自定义手牌」。
 * 整套角色皮肤、语音和卡包属于模组，在模组页管；启动器自己的背景在设置里。
 *
 * 左边挑素材或手牌，右边实时预览当前效果与游戏内显示方式，改了当场看得到。
 */

type LookTab = 'lobby' | 'cards';
type FillMode = 'cover' | 'contain' | 'stretch';

const sameName = (a: string, b: string) => a.toLowerCase() === b.toLowerCase();

/** 文件名排最前的一个。和游戏里的星枢插件一样按大写比；后端给的清单按小写排，“_”开头的次序不同。 */
const firstByName = (files: LobbyMedia[]) => [...files].sort((a, b) => (a.fileName.toUpperCase() < b.fileName.toUpperCase() ? -1 : 1))[0];

function kindWord(kind: string, zh: boolean): string {
  if (kind === 'image') return zh ? '图片' : 'Image';
  if (kind === 'video') return zh ? '视频' : 'Video';
  return zh ? '动效包' : 'Animation pack';
}

export function GameLookPage() {
  const launch = useLaunch();
  const mods = useMods();
  const { zh, installationId } = launch;
  const desktop = isTauriRuntime();
  const ready = desktop && Boolean(installationId);

  const [searchParams, setSearchParams] = useSearchParams();
  const activeTab: LookTab = searchParams.get('tab') === 'cards' ? 'cards' : 'lobby';
  const setActiveTab = (next: LookTab) => {
    setSearchParams(next === 'cards' ? { tab: 'cards' } : {}, { replace: true });
  };

  const lobby = useLobby(installationId, ready);
  const cardArt = useCardArt(installationId, ready);
  const { state, busy } = lobby;
  const cardEditedCount = countCardArtChoices(cardArt.state?.config.choices ?? '');
  /** 正在选文件或添加，是从哪个按钮开始的。 */
  const [adding, setAdding] = useState<'image' | 'video' | null>(null);
  const [notice, setNotice] = useState<{ text: string; bad?: boolean } | null>(null);
  /** 在这一页点过“启用此模组”。启用以后黄条就没了，要接着说什么时候生效。 */
  const [turnedOn, setTurnedOn] = useState(false);
  const failed = (issue: unknown) => setNotice({ text: errorText(issue, zh), bad: true });
  const said = useRef<HTMLParagraphElement>(null);
  // 原因写在预览图的按钮下面。素材多时滚下去删最后几个，没删掉的话那里已经滚出画面。
  useEffect(() => {
    if (notice?.bad) said.current?.scrollIntoView({ block: 'nearest' });
  }, [notice]);

  // “打开素材文件夹”之后，用户会在资源管理器里放图片、删图片，回来时清单要跟上。
  useWindowReturn(() => {
    void lobby.read();
    void cardArt.read();
  });

  const tabs = (
    <div className="xs-look-tabs">
      <Choice<LookTab>
        label={zh ? '游戏外观分类' : 'Game look section'}
        value={activeTab}
        onChange={setActiveTab}
        options={[
          ['lobby', zh ? '大厅背景' : 'Lobby background'],
          ['cards', zh ? '自定义手牌' : 'Custom card art', cardEditedCount > 0 ? String(cardEditedCount) : undefined],
        ]}
      />
    </div>
  );

  const footnote = (
    <p className="xs-muted xs-small">
      {zh ? '整套卡包、语音和角色皮肤属于模组，' : 'Full card packs, voices and skins are mods: '}
      <Link className="xs-look-foot-link" to="/extensions/launcher">
        {zh ? '可在模组页安装和启用' : 'install and toggle them on the Mods page'}
      </Link>
      {zh ? '。如需更换星枢自身的背景，' : '. For XingShu’s own background, '}
      <Link className="xs-look-foot-link" to="/settings">
        {zh ? '请前往设置' : 'go to Settings'}
      </Link>
      {zh ? '。' : '.'}
    </p>
  );

  if (activeTab === 'cards') {
    return <CardArtLookSection cardArt={cardArt} desktop={desktop} ready={ready} tabs={tabs} footnote={footnote} />;
  }

  const cfg = state?.config;
  const picked = cfg?.selectedFile;
  // 选中的素材在文件夹里被删掉或改了名时，插件改放文件名排最前的一个，这里说的要和游戏里一致。
  const current = (state && cfg?.enabled && ((picked && state.files.find((file) => sameName(file.fileName, picked))) || firstByName(state.files))) || null;

  // 大厅背景由游戏里的星枢插件显示：插件没装上，就不能说“回到大厅即可看到”。有冲突的文件时，启动游戏也不会装它。
  const issue = launch.pluginIssue ?? (launch.conflict ? launch.blocker : null);
  const noPlugin = Boolean(issue) || launch.disk?.state === 'installable';
  // 插件里管这件事的是一个官方模组，它没启用，背景也不会出来。清单还没读完时先不说。
  const lobbyMod = mods.items.find((item) => item.officialMod?.id === 'lobby-background');
  const modOff = mods.ready && lobbyMod !== undefined && !lobbyMod.enabled;
  // 当前的游戏版本用不了这个模组，启用着也不会出来。
  const paused = !noPlugin && Boolean(lobbyMod?.paused);
  const shows = !noPlugin && !modOff && !paused;
  const when = !shows ? '' : launch.action === 'running' ? (zh ? '回到大厅后生效。' : 'It applies when you return to the lobby.') : zh ? '下次进入大厅即可看到。' : 'It shows the next time you are in the lobby.';

  const change = (patch: Partial<LobbyConfig>, done = '', wait = 0) => {
    setNotice(null);
    lobby.change(patch, wait).then(() => done && setNotice({ text: done }), failed);
  };

  const add = async (mode: 'image' | 'video') => {
    if (!ready || busy || adding) return;
    setAdding(mode);
    setNotice(null);
    try {
      const paths = await invoke<string[]>('customize_pick_files', {
        title:
          mode === 'image'
            ? zh ? '选择大厅背景图片' : 'Pick a picture for the lobby background'
            : zh ? '选择大厅背景视频或动效包' : 'Pick a video or an animation pack for the lobby background',
        filter:
          mode === 'image'
            ? `${zh ? '图片' : 'Images'} (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp`
            : `${zh ? '视频或动效包' : 'Videos and animation packs'} (*.mp4;*.webm;*.mov;*.m4v;*.usm;*.bundle;*.xsvid)|*.mp4;*.webm;*.mov;*.m4v;*.usm;*.bundle;*.xsvid`,
        multi: true,
      });
      if (!paths?.length) return;
      const next = await lobby.add(paths);
      setNotice({
        text: zh ? `已添加并设为大厅背景：${next.config.selectedFile}。${when}` : `Added and set as the lobby background: ${next.config.selectedFile}. ${when}`,
      });
    } catch (issue) {
      failed(issue);
    } finally {
      setAdding(null);
    }
  };

  const remove = (fileName: string) => {
    if (busy) return;
    setNotice(null);
    lobby.drop(fileName).then(() => setNotice({ text: zh ? `已删除 ${fileName}。` : `Deleted ${fileName}.` }), failed);
  };

  const reading = zh ? '正在读取游戏当前的背景…' : 'Reading the current background…';
  const headline = !desktop
    ? zh ? '更换大厅背景要在星枢启动器里操作。' : 'Changing the lobby background needs the XingShu launcher.'
    : !installationId
      ? launch.target.busy ? reading : zh ? '先告诉星枢游戏装在哪，才能更换大厅背景。' : 'Tell XingShu where the game is before changing the lobby background.'
      : !state
        ? lobby.unread ? (zh ? '未能读取大厅背景。' : 'Could not read the lobby background.') : reading
        : current && issue
          ? zh ? `你的大厅背景${issue.effect}。` : `Your lobby background ${issue.effect}.`
          : current && paused
            ? zh ? `你的大厅背景${notForNow(zh)}。` : 'Your lobby background will not show for now.'
          : current && modOff
            ? zh ? '你的大厅背景暂时不会生效。' : 'Your lobby background will not show for now.'
            : current && noPlugin
              ? zh ? '安装星枢插件后，你的大厅背景才会生效。' : 'Your lobby background takes effect once the XingShu plugin is installed.'
              : current
                ? zh ? '大厅现在用的是你自己的背景。' : 'The lobby is using your own background.'
                : zh ? '大厅现在是游戏自带的背景。' : 'The lobby is using the game’s own background.';

  const urlOf = (file: LobbyMedia) =>
    `http://lobby-media.localhost/${encodeURIComponent(installationId)}/${encodeURIComponent(file.fileName)}?v=${file.modifiedAt}-${file.sizeBytes}`;

  return (
    <div className="xs-page xs-page--pick xs-lobby" data-update-busy={adding || busy ? 'true' : undefined}>
      <div className="xs-page-main">
        {tabs}
        <header className="xs-look-head">
          <h1 className="xs-h-page">{headline}</h1>
          {current ? (
            <p className="xs-muted xs-look-facts">
              {[current.fileName, kindWord(current.kind, zh), formatBytes(current.sizeBytes)].join(zh ? '，' : ', ')}
            </p>
          ) : state ? (
            <p className="xs-muted">
              {zh
                ? `选择一张图片或一段视频，星枢会将其添加到游戏${shows ? '，回到大厅即可看到' : ''}。`
                : `Pick a picture or a video, and XingShu puts it into the game${shows ? ' for the next time you are in the lobby' : ''}.`}
            </p>
          ) : Boolean(lobby.unread) && ready ? (
            <p className="xs-muted">{errorText(lobby.unread, zh)}</p>
          ) : null}
          {desktop && !installationId && !launch.target.busy && (
            <div className="xs-look-actions">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => launch.setLocationOpen(true)}>
                {zh ? '选择游戏位置' : 'Pick the game folder'}
              </button>
            </div>
          )}
          {!state && Boolean(lobby.unread) && ready && (
            <div className="xs-look-actions">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => void lobby.read()}>
                {zh ? '重试' : 'Try again'}
              </button>
            </div>
          )}
          {current && issue ? (
            <div className="xs-note xs-look-note xs-lobby-note">
              <p>
                {zh
                  ? `大厅背景由星枢插件显示。${issue.title}，这里的设置${issue.effect}。`
                  : `The lobby background is drawn by the XingShu plugin. ${issue.title}, so these settings ${issue.effect}.`}
              </p>
              <Link className="xs-btn xs-btn--outline xs-btn--sm" to="/extensions/launcher">
                {zh ? '前往模组页查看' : 'See the Mods page'}
              </Link>
            </div>
          ) : current && paused && lobbyMod ? (
            <p className="xs-look-aside">
              {zh ? `大厅背景由官方模组“${lobbyMod.name}”显示。${pausedNote(zh, launch.pausedUntil)}` : `The lobby background is drawn by the official mod “${lobbyMod.name}”. ${pausedNote(zh, launch.pausedUntil)}`}
            </p>
          ) : current && modOff ? (
            <ModOffNote mod={lobbyMod} zh={zh} onTry={() => setTurnedOn(true)} />
          ) : current && noPlugin ? (
            <p className="xs-look-aside">
              {zh ? '大厅背景由星枢插件显示。从星枢启动游戏时会自动安装插件。' : 'The XingShu plugin draws the lobby background. Launching the game from XingShu installs it.'}
            </p>
          ) : current && turnedOn && lobbyMod ? (
            <p className="xs-look-aside" role="status">
              {zh ? `已启用“${lobbyMod.name}”，下次启动游戏时生效。` : `${lobbyMod.name} is on. It takes effect on the next launch.`}
            </p>
          ) : null}
        </header>

        {state && state.files.length > 0 && (
          <section aria-labelledby="xs-look-media">
            <div className="xs-look-section-head">
              <h2 className="xs-h-section" id="xs-look-media">
                {zh ? '已添加的素材' : 'Your files'}
                <span className="xs-muted">{state.files.length}</span>
              </h2>
              <OpenFolder installationId={installationId} zh={zh} onFail={failed} />
            </div>
            <ul className="xs-lobby-grid">
              {state.files.map((file) => {
                const using = current !== null && sameName(current.fileName, file.fileName);
                return (
                  <li key={file.fileName} className="xs-lobby-item" data-on={using || undefined}>
                    <button
                      type="button"
                      className="xs-lobby-pick"
                      aria-pressed={using}
                      title={file.fileName}
                      onClick={() => {
                        if (!using) change({ enabled: true, selectedFile: file.fileName }, zh ? `已设为大厅背景。${when}` : `Set as the lobby background. ${when}`);
                      }}
                    >
                      <span className="xs-lobby-pic">
                        <Picture file={file} url={urlOf(file)} />
                      </span>
                      <span className="xs-lobby-name">
                        {using && <span className="xs-dot" aria-hidden="true" />}
                        <span>{file.fileName}</span>
                      </span>
                      <span className="xs-lobby-facts">
                        {using ? (zh ? '正在使用' : 'In use') : `${kindWord(file.kind, zh)}${zh ? '，' : ', '}${formatBytes(file.sizeBytes)}`}
                      </span>
                    </button>
                    <DeleteFile name={file.fileName} zh={zh} onConfirm={() => remove(file.fileName)} />
                  </li>
                );
              })}
            </ul>
          </section>
        )}

        {footnote}
      </div>

      {ready && (
        <aside className="xs-page-side" aria-label={zh ? '大厅背景' : 'Lobby background'}>
          <div className="xs-lobby-stage" data-empty={!current || undefined}>
            {current && cfg ? (
              <Picture
                file={current}
                url={urlOf(current)}
                playing
                style={{
                  objectFit: cfg.fillMode === 'stretch' ? 'fill' : cfg.fillMode === 'contain' ? 'contain' : 'cover',
                  filter: `brightness(${Math.max(0.3, Math.min(1, cfg.brightness ?? 1))})`,
                }}
              />
            ) : (
              <span className="xs-lobby-none">
                <EntryGlyph name="look" />
                {state && <span>{zh ? '游戏自带的背景' : 'The game’s own background'}</span>}
              </span>
            )}
          </div>
          {state && (
            <div className="xs-lobby-actions">
              <button type="button" className="xs-btn xs-btn--primary" aria-disabled={Boolean(adding) || busy || undefined} aria-busy={adding === 'image' || undefined} onClick={() => void add('image')}>
                <Swap
                  words={zh ? ['选择图片', '更换图片', '正在添加…'] : ['Pick a picture', 'Change picture', 'Adding…']}
                  now={adding === 'image' && busy ? (zh ? '正在添加…' : 'Adding…') : current ? (zh ? '更换图片' : 'Change picture') : zh ? '选择图片' : 'Pick a picture'}
                />
              </button>
              <button type="button" className="xs-btn xs-btn--outline" aria-disabled={Boolean(adding) || busy || undefined} aria-busy={adding === 'video' || undefined} onClick={() => void add('video')}>
                <Swap
                  words={zh ? ['选择视频或动效包', '正在添加…'] : ['Pick a video', 'Adding…']}
                  now={adding === 'video' && busy ? (zh ? '正在添加…' : 'Adding…') : zh ? '选择视频或动效包' : 'Pick a video'}
                />
              </button>
              {current ? (
                <button type="button" className="xs-link" onClick={() => change({ enabled: false }, zh ? '已恢复为游戏自带的背景。' : 'Back to the game’s own background.')}>
                  {zh ? '恢复游戏自带背景' : 'Use the game’s own'}
                </button>
              ) : state.files.length === 0 ? (
                <OpenFolder installationId={installationId} zh={zh} onFail={failed} />
              ) : null}
            </div>
          )}
          {notice && (
            <p ref={said} className={notice.bad ? 'xs-lobby-say xs-setp-bad' : 'xs-lobby-say'} role={notice.bad ? 'alert' : 'status'}>
              {notice.text}
            </p>
          )}
          {current ? (
            <p className="xs-muted xs-small">
              {current.kind === 'image' || current.kind === 'video'
                ? zh ? '预览仅为示意，以游戏内为准。' : 'A rough preview; the game is the final word.'
                : zh ? '动效包无法在此预览。' : 'Animation packs cannot be previewed here.'}
              {shows && (zh ? '游戏运行时也可更换，回到大厅后生效。' : ' You can swap it while the game is running; it applies when you return to the lobby.')}
            </p>
          ) : state ? (
            <p className="xs-muted xs-small">
              {zh
                ? '图片支持 PNG、JPG、WebP、BMP。视频支持 MP4、WebM、MOV，也可使用游戏的 .usm、.bundle 与 .xsvid 动效包。'
                : 'Pictures: PNG, JPG, WebP, BMP. Videos: MP4, WebM, MOV, or .usm, .bundle and .xsvid animation packs.'}
            </p>
          ) : null}
          {state && cfg && state.files.length > 0 && (
            <ShowSection cfg={cfg} moving={state.files.some((file) => file.kind !== 'image')} zh={zh} onChange={change} />
          )}
        </aside>
      )}
    </div>
  );
}

/** 显示一个素材。读不出来的，和没法在这里播放的，画一个图形代替。 */
function Picture({ file, url, playing = false, style }: { file: LobbyMedia; url: string; playing?: boolean; style?: CSSProperties }) {
  const [broken, setBroken] = useState(false);
  useEffect(() => setBroken(false), [url]);
  if (!broken && file.kind === 'image') {
    return <img src={file.previewDataUrl || url} alt="" loading="lazy" decoding="async" style={style} onError={() => setBroken(true)} />;
  }
  if (!broken && file.kind === 'video') {
    return playing ? (
      <video key={url} src={url} autoPlay loop muted playsInline style={style} onError={() => setBroken(true)} />
    ) : (
      // 只读开头一小段，停在第一帧当封面。
      <video src={url} muted playsInline preload="metadata" tabIndex={-1} onError={() => setBroken(true)} />
    );
  }
  return (
    <span className="xs-lobby-none">
      <EntryGlyph name={file.kind === 'image' ? 'look' : 'replay'} />
    </span>
  );
}

/** 删的是游戏文件夹里的那一份，原来的文件还在，但也要再点一次才删。 */
function DeleteFile({ name, zh, onConfirm }: { name: string; zh: boolean; onConfirm: () => void }) {
  const [armed, setArmed] = useState(false);
  useEffect(() => {
    if (!armed) return undefined;
    const timer = window.setTimeout(() => setArmed(false), 4000);
    return () => window.clearTimeout(timer);
  }, [armed]);
  return (
    <button
      type="button"
      className="xs-lobby-del"
      data-armed={armed || undefined}
      aria-label={armed ? (zh ? `再次点击，从游戏中删除 ${name}` : `Click again to delete ${name}`) : zh ? `删除 ${name}` : `Delete ${name}`}
      title={armed ? undefined : zh ? '从游戏中删除' : 'Delete from the game'}
      onBlur={() => setArmed(false)}
      onClick={() => {
        if (armed) onConfirm();
        setArmed(!armed);
      }}
    >
      {armed ? (zh ? '再次点击删除' : 'Click again') : <Mark name="close" />}
    </button>
  );
}

function OpenFolder({ installationId, zh, onFail }: { installationId: string; zh: boolean; onFail: (issue: unknown) => void }) {
  return (
    <button type="button" className="xs-link" onClick={() => void invoke('customize_open_lobby_bg_dir', { installationId }).catch(onFail)}>
      {zh ? '打开素材文件夹' : 'Open the folder'}
    </button>
  );
}

/** 背景已经设好，只差启用管这件事的官方模组：就在这里启用，不用去模组页找。 */
function ModOffNote({ mod, zh, onTry }: { mod: ModItem; zh: boolean; onTry: () => void }) {
  const mods = useMods();
  const { held, why } = useModsHold();
  const working = mods.pendingKey === mod.key;
  const failed = mods.notice?.kind === 'error' && mods.notice.about?.key === mod.key ? mods.notice.text : '';
  const words = zh ? ['启用此模组', '正在启用…'] : ['Turn it on', 'Turning on…'];
  return (
    <div className="xs-note xs-look-note xs-lobby-note">
      <p role={failed ? 'alert' : undefined}>
        {failed || (zh ? `大厅背景由官方模组“${mod.name}”显示，它尚未启用。${why}` : `The lobby background is drawn by the official mod “${mod.name}”, which is off. ${why}`)}
      </p>
      <button
        type="button"
        className="xs-btn xs-btn--outline xs-btn--sm"
        aria-disabled={held || working || undefined}
        aria-busy={working || undefined}
        onClick={() => {
          if (held || working) return;
          onTry();
          void mods.toggle(mod);
        }}
      >
        <Swap words={words} now={words[working ? 1 : 0]} />
      </button>
    </div>
  );
}

/** 游戏里怎么显示。改一样，右边的图当场跟着变。 */
function ShowSection({ cfg, moving, zh, onChange }: { cfg: LobbyConfig; moving: boolean; zh: boolean; onChange: (patch: Partial<LobbyConfig>, done?: string, wait?: number) => void }) {
  const fill: FillMode = cfg.fillMode === 'contain' ? 'contain' : cfg.fillMode === 'stretch' ? 'stretch' : 'cover';
  const fillNotes: Record<FillMode, [string, string]> = {
    cover: ['保持比例铺满屏幕，边缘可能被裁切。', 'Fills the screen and keeps proportions; edges may be cropped.'],
    contain: ['完整显示整张画面，两侧可能留空。', 'Shows the whole picture; the sides may stay empty.'],
    stretch: ['拉伸至满屏，画面可能变形。', 'Stretches to fill the screen; the picture may distort.'],
  };
  return (
    <section className="xs-setlist" aria-labelledby="xs-look-how">
      <h2 className="xs-h-section xs-page-section" id="xs-look-how">
        {zh ? '游戏内显示方式' : 'How it shows in the game'}
      </h2>
      <div className="xs-rows">
        <SettingRow title={zh ? '画面填充方式' : 'How the picture fits'} note={fillNotes[fill][zh ? 0 : 1]}>
          <Choice<FillMode>
            label={zh ? '画面填充方式' : 'How the picture fits'}
            value={fill}
            onChange={(next) => onChange({ fillMode: next })}
            options={[
              ['cover', zh ? '铺满' : 'Fill'],
              ['contain', zh ? '完整显示' : 'Fit'],
              ['stretch', zh ? '拉伸' : 'Stretch'],
            ]}
          />
        </SettingRow>
        <SettingRow title={zh ? '画面亮度' : 'Brightness'} note={zh ? '背景过亮、看不清按钮时可适当调暗。' : 'Turn it down when a bright background hides the buttons.'}>
          <Range
            label={zh ? '画面亮度' : 'Brightness'}
            value={Math.round(cfg.brightness * 100)}
            min={30}
            max={100}
            live
            onCommit={(next) => onChange({ brightness: next / 100 }, '', 350)}
          />
        </SettingRow>
        <SwitchRow
          title={zh ? '选角、房间、商店也使用此背景' : 'Use it in character select, rooms and the shop too'}
          checked={cfg.syncSubPanels}
          onChange={(next) => onChange({ syncSubPanels: next })}
        />
        <SwitchRow
          title={zh ? '关闭游戏原有的大厅音乐' : 'Mute the game’s own lobby music'}
          note={zh ? '仅在大厅中关闭，进入对局后自动恢复。' : 'Only in the lobby; it comes back when a match starts.'}
          checked={cfg.muteVanillaBgm}
          onChange={(next) => onChange({ muteVanillaBgm: next })}
        />
        {moving && (
          <SwitchRow
            title={zh ? '播放视频自带的声音' : 'Play the video’s own sound'}
            note={zh ? '仅对视频有效。关闭时视频静音播放。' : 'Videos only. When off, the video plays muted.'}
            checked={!cfg.muted}
            onChange={(next) => onChange({ muted: !next })}
          />
        )}
        {moving && !cfg.muted && (
          <SettingRow title={zh ? '视频音量' : 'Video volume'}>
            <Range
              label={zh ? '视频音量' : 'Video volume'}
              value={Math.round(cfg.volume * 100)}
              min={0}
              max={100}
              onCommit={(next) => onChange({ volume: next / 100 })}
            />
          </SettingRow>
        )}
      </div>
    </section>
  );
}
