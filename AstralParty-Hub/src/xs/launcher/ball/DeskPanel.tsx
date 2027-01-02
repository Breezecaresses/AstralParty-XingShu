import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { isTauriRuntime } from '../../../shared/runtime';
import { ModGlyph } from '../Glyph';
import { DeskPicker } from './DeskPicker';
import { roughSize } from './sizes';
import { deskBall, useBallZh, useDeskBall, usePanelKind, usePresets, type DeskBallState, type PanelKind } from './useDeskBall';
import { switchName, tipOf, titleOf } from './words';
import './ball.css';

type OpenPanel = ReturnType<typeof usePanelKind>[1];

/**
 * 球旁边的小窗，单独一个透明的窗口，提示、常用开关、换小人三种内容轮着用。
 * 内容先照自己的大小排好，量出来告诉后端，后端按它调窗口、摆到球旁边；摆好之前不露面，免得看到它跳一下。
 */
export function DeskPanel() {
  const state = useDeskBall();
  const zh = useBallZh();
  const [kind, panel] = usePanelKind();
  const sheet = useRef<HTMLDivElement>(null);
  const [placed, setPlaced] = useState<PanelKind>(null);
  const shown = state ? kind : null;

  useLayoutEffect(() => {
    const box = sheet.current;
    if (!shown || !box) {
      setPlaced(null);
      return;
    }
    let active = true;
    let last = '';
    const fit = () => {
      const { width, height } = box.getBoundingClientRect();
      const size = `${Math.ceil(width)} ${Math.ceil(height)}`;
      if (!width || size === last) return;
      last = size;
      void deskBall.panel(shown, width, height).then(() => {
        if (active) setPlaced(shown);
      });
    };
    fit();
    const watch = new ResizeObserver(fit);
    watch.observe(box);
    return () => {
      active = false;
      watch.disconnect();
    };
  }, [shown]);

  // 开着小窗、换小人时键盘归它，Tab 从第一个按钮开始。
  const ready = placed !== null && placed === shown;
  useEffect(() => {
    if (!ready || shown === 'tip') return;
    sheet.current?.focus({ preventScroll: true });
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !event.isComposing) void panel(null);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [ready, shown, panel]);

  if (!state || !shown) return null;
  return (
    <div
      ref={sheet}
      className="xs-desk-sheet"
      lang={zh ? 'zh-CN' : 'en'}
      data-kind={shown}
      data-ready={ready || undefined}
      data-preview={!isTauriRuntime() || undefined}
      tabIndex={-1}
      role={shown === 'tip' ? undefined : 'dialog'}
      aria-label={shown === 'tip' ? undefined : shown === 'picker' ? (zh ? '换小人' : 'Change the figure') : titleOf(state, zh)}
    >
      {shown === 'tip' ? <TipCard state={state} zh={zh} panel={panel} /> : shown === 'menu' ? <Menu state={state} zh={zh} panel={panel} /> : <DeskPicker state={state} zh={zh} onClose={() => void panel(null)} />}
    </div>
  );
}

function TipCard({ state, zh, panel }: { state: DeskBallState; zh: boolean; panel: OpenPanel }) {
  const { title, lines, hot } = tipOf(state, zh);
  const words = (
    <>
      {title}
      {lines.map((line) => (
        <small key={line}>{line}</small>
      ))}
    </>
  );
  if (!hot) return <div className="xs-desk-tip" role="status">{words}</div>;
  return (
    <button
      type="button"
      className="xs-desk-tip"
      data-hot
      onClick={() => void panel(null).then(deskBall.back)}
    >
      {words}
    </button>
  );
}

function Menu({ state, zh, panel }: { state: DeskBallState; zh: boolean; panel: OpenPanel }) {
  const { phase, installationId, quick } = state;
  const idle = phase === 'idle';
  const unlinked = phase === 'unlinked';
  const presets = usePresets(idle ? installationId : '');
  const [hiding, setHiding] = useState(false);
  /** 先收起小窗再做别的。收起时后端会把焦点还给原来的窗口，反过来会盖掉刚叫到前面的那个。 */
  const leave = (then: () => unknown) => void panel(null).then(then);

  // 藏起来以后这里就点不到了，先说清去哪里叫回来。
  if (hiding) {
    return (
      <section className="xs-desk-menu" role="alertdialog" aria-labelledby="xs-desk-hide" aria-describedby="xs-desk-hide-how">
        <h1 id="xs-desk-hide">{zh ? '隐藏桌面上的悬浮球？' : 'Hide the ball on the desktop?'}</h1>
        <p id="xs-desk-hide-how">
          {zh
            ? '要再显示，右键任务栏右下角的星枢图标（可能收在“∧”里），点“在桌面上显示悬浮球”；星枢的设置里也能打开。游戏里的悬浮球不受影响。'
            : 'To show it again, right-click the XingShu icon in the taskbar corner (it may be behind the “∧”) and tick the line about the ball (在桌面上显示悬浮球), or turn it on in Settings. The ball in the game stays.'}
        </p>
        <footer>
          <button type="button" autoFocus onClick={() => setHiding(false)}>
            {zh ? '取消' : 'Cancel'}
          </button>
          <button type="button" data-do onClick={() => leave(deskBall.hide)}>
            {zh ? '隐藏' : 'Hide'}
          </button>
        </footer>
      </section>
    );
  }

  return (
    <section className="xs-desk-menu">
      <h1>
        {titleOf(state, zh)}
        <button type="button" onClick={() => void panel('picker', ...roughSize('picker'))}>
          {zh ? '换小人' : 'Figure'}
        </button>
      </h1>
      {idle && (
        <button
          type="button"
          className="xs-desk-big"
          onClick={() => {
            // 刚换的方案要先交过去，再启动。
            presets.settle();
            leave(() => deskBall.ask('launch'));
          }}
        >
          {installationId ? (zh ? '启动游戏' : 'Launch game') : zh ? '选择游戏位置' : 'Pick the game folder'}
        </button>
      )}
      {idle && presets.names.length > 0 && <PresetRow presets={presets} zh={zh} />}
      {(phase === 'away' || phase === 'inside' || unlinked) && (
        <button
          type="button"
          className="xs-desk-big"
          data-apart
          onClick={() => leave(deskBall.back)}
        >
          {zh ? '回到游戏' : 'Back to the game'}
        </button>
      )}
      {!unlinked && quick.length > 0 && (
        <div className="xs-desk-quick">
          {quick.map(({ id, name, on }) => (
            <button key={id} type="button" role="switch" aria-checked={on} onClick={() => void deskBall.flip(id, !on)}>
              <ModGlyph id={`xingshu.launcher.${id}`} name={name} />
              <span>{switchName(id, name, zh)}</span>
              <i aria-hidden="true" />
            </button>
          ))}
        </div>
      )}
      {idle && quick.length > 0 && <p>{zh ? '开关在下次进入游戏时生效。' : 'Switches take effect the next time you enter the game.'}</p>}
      {unlinked && (
        <p>{zh ? '星枢插件没有连上，开关在游戏里改不了。' : 'The XingShu plugin is not connected, so switches cannot be changed while the game runs.'}</p>
      )}
      <footer>
        <button
          type="button"
          onClick={() => leave(deskBall.openHub)}
        >
          {zh ? '打开星枢' : 'Open XingShu'}
        </button>
        <button
          type="button"
          onClick={() => setHiding(true)}
        >
          {zh ? '隐藏悬浮球' : 'Hide the ball'}
        </button>
      </footer>
    </section>
  );
}

/** 点一下换成下一个方案。 */
function PresetRow({ presets: { name, alone, next }, zh }: { presets: ReturnType<typeof usePresets>; zh: boolean }) {
  const now = name || (zh ? '未使用' : 'None');
  const label = zh ? '模组方案' : 'Mod preset';
  if (alone) {
    return (
      <p className="xs-desk-preset">
        {label}
        <b>{now}</b>
      </p>
    );
  }
  return (
    <button type="button" className="xs-desk-preset" aria-label={zh ? `模组方案，现在是${now}，点击更换` : `Mod preset, now ${now}. Click to change`} onClick={next}>
      {label}
      <b>{now} ›</b>
    </button>
  );
}
