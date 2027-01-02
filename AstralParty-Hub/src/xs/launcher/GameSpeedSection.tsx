import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { Choice, Range, Sentences, SettingRow, SwitchRow } from './controls';
import { errorText } from './errorText';
import { bindingLabel, bindingOf, hasUnknown, heldNames, isModifierCode, keyOfCode, keyOfMouse, LONE_CTRL, takenBy, type GameSpeed, type SpeedEngine, type SpeedKeyField, type SpeedKeys } from './gameSpeedKeys';
import { useWindowReturn } from './useWindowReturn';
import './gameSpeed.css';

type Change = Partial<GameSpeed>;

const PRESETS = ['1.5', '2', '3', '5'] as const;
type Times = (typeof PRESETS)[number] | 'own';
const STEPS = [0.1, 0.25, 0.5, 1];

/** 系统组件在不在。other 是同名文件由别的工具放着。 */
interface SpeedComponent {
  state: 'none' | 'ready' | 'old' | 'other';
  running: boolean;
  /** 别的工具的文件还让在一边，移除组件时放回。 */
  kept: boolean;
}

/**
 * 加速设置存在游戏文件夹的 `xingshu/game-speed.ini`，游戏和启动器共用，谁改了另一边都看得到。
 * 存的时候只交出改了的那几项，其余由后端照文件里现在的写；文件里没有的一直不写，游戏就不会改那一项。
 */
function useGameSpeed(installationId: string) {
  const [settings, setSettings] = useState<GameSpeed | null>(null);
  const [unread, setUnread] = useState<unknown>(null);
  const [unsaved, setUnsaved] = useState<unknown>(null);
  const turn = useRef(0);
  const queue = useRef<Promise<unknown>>(Promise.resolve());

  const read = useCallback(async () => {
    const at = ++turn.current;
    try {
      await queue.current;
      const found = await invoke<GameSpeed>('launcher_get_game_speed', { installationId });
      if (turn.current !== at) return;
      setSettings(found);
      setUnread(null);
    } catch (issue) {
      if (turn.current === at) setUnread(issue);
    }
  }, [installationId]);

  useEffect(() => {
    void read();
    return () => {
      turn.current += 1;
    };
  }, [read]);
  useWindowReturn(() => void read());

  const change = (patch: Change) => {
    const at = ++turn.current;
    setUnsaved(null);
    setSettings((now) => now && { ...now, ...patch });
    const job = queue.current.then(() => invoke<GameSpeed>('launcher_save_game_speed', { installationId, change: patch }));
    queue.current = job.catch(() => undefined);
    job.then(
      (saved) => {
        if (turn.current === at) setSettings(saved);
      },
      (issue) => {
        setUnsaved(issue);
        if (turn.current === at) void read();
      },
    );
  };

  return { settings, unread, unsaved, read, change };
}

/**
 * 加速方式和系统组件。选“系统组件”时没有装就先装上，装着的时候换来换去不用再动游戏文件夹。
 * 装上和移除时，后端会一起改好加速方式，所以之后要重新读一次设置。
 */
function EngineRow({
  installationId,
  engine,
  zh,
  onPick,
  onMoved,
}: {
  installationId: string;
  engine: SpeedEngine | null;
  zh: boolean;
  onPick: (next: SpeedEngine) => void;
  onMoved: () => void;
}) {
  const [component, setComponent] = useState<SpeedComponent | null>(null);
  const [issue, setIssue] = useState<unknown>(null);
  const [busy, setBusy] = useState<'install' | 'remove' | null>(null);
  const [asking, setAsking] = useState(false);
  const turn = useRef(0);

  const look = useCallback(async () => {
    const at = ++turn.current;
    try {
      const found = await invoke<SpeedComponent>('launcher_get_speed_component', { installationId });
      if (turn.current === at) setComponent(found);
    } catch (problem) {
      if (turn.current === at) setIssue(problem);
    }
  }, [installationId]);
  useEffect(() => {
    void look();
    return () => {
      turn.current += 1;
    };
  }, [look]);
  useWindowReturn(() => {
    if (!busy) void look();
  });

  const move = async (install: boolean, replace = false) => {
    const at = ++turn.current;
    setBusy(install ? 'install' : 'remove');
    setIssue(null);
    setAsking(false);
    try {
      const now = await invoke<SpeedComponent>('launcher_change_speed_component', { installationId, install, replace });
      if (turn.current === at) setComponent(now);
    } catch (problem) {
      if (turn.current === at) {
        setIssue(problem);
        void look();
      }
    } finally {
      setBusy(null);
      onMoved();
    }
  };
  const install = () => {
    if (component?.state === 'other') setAsking(true);
    else void move(true);
  };
  const pick = (next: SpeedEngine) => {
    setIssue(null);
    setAsking(false);
    if (next === 'game' || component?.state === 'ready') onPick(next);
    else if (component?.state === 'old' && component.running) onPick(next);
    else install();
  };

  const state = component?.state;
  const effectiveEngine: SpeedEngine = engine ?? 'system';
  const lost = effectiveEngine === 'system' && (state === 'none' || state === 'other');
  const away = state === 'none' && component?.kept;
  const note = busy === 'install'
    ? zh ? '正在安装系统组件…' : 'Installing the system component…'
    : busy === 'remove'
    ? away
      ? zh ? '正在放回原来的文件…' : 'Putting the earlier file back…'
      : zh ? '正在移除系统组件…' : 'Removing the system component…'
    : issue
    ? zh ? `未能完成：${errorText(issue, zh)}` : `That did not work: ${errorText(issue, zh)}`
    : asking
    ? zh
      ? '游戏文件夹里已经有别的工具放的 version.dll，比如别的模组加载器或变速工具。替换后那个工具不再载入，原来的文件会留一份，移除组件时自动放回。'
      : 'Another tool, such as a mod loader or a speed tool, has put its own version.dll into the game folder. If you replace it, that tool no longer loads. Its file is kept and put back when you remove the component.'
    : away
    ? zh
      ? '系统组件不见了，可能被杀毒软件移走。别的工具原来的 version.dll 还留着，可以放回，也可以重新安装组件。'
      : 'The system component is gone, perhaps taken by antivirus software. The version.dll of the other tool is still kept: put it back, or install the component again.'
    : lost && state === 'other'
    ? zh
      ? '游戏文件夹里已有别的工具的 version.dll，未自动覆盖。游戏内会自动回退到“游戏内”加速；如需使用系统组件请点击下方“安装组件”备份替换。'
      : 'Another tool’s version.dll is present and was left untouched. The game will fall back to “In the game” speed; click “Install” to back it up and switch to the system component.'
    : lost
    ? zh
      ? '电脑端默认使用“系统组件”。下次通过启动器启动游戏或点击下方“安装组件”时会自动部署；若未安装，游戏内会自动回退为“游戏内”加速。'
      : 'PC defaults to “System component”. It installs automatically on launch or when you click “Install”; if unavailable, the game falls back to “In the game”.'
    : state === 'old'
    ? component?.running
      ? zh ? '当前仍是旧版系统组件，退出游戏后点击“更新组件”即可升级到星枢内置新版。' : 'An older system component is installed. Close the game and click “Update” to install the newer built-in build.'
      : zh ? '当前仍是旧版系统组件，点击下方“更新组件”或重新选择“系统组件”即可升级到星枢内置新版。' : 'An older system component is installed. Click “Update” or select “System component” to upgrade to the built-in build.'
    : state === 'ready'
    ? effectiveEngine === 'system'
      ? zh
        ? '电脑端默认使用星枢内置系统组件（version.dll），由底层系统时钟独立加速。'
        : 'PC defaults to the built-in XingShu system component (version.dll), driving speed via the OS clock.'
      : zh
        ? '星枢内置系统组件已安装（version.dll），当前已手动切为“游戏内”加速；随时可切回“系统组件”。'
        : 'The built-in XingShu system component (version.dll) is installed, while “In the game” is currently selected. Switch back any time.'
    : zh
    ? '电脑端默认使用“系统组件”（安装星枢自带的 version.dll，由底层系统时钟驱动游戏进程）。也可随时改用“游戏内”（Unity 引擎时钟）。'
    : 'PC defaults to “System component” (XingShu’s built-in version.dll via the OS clock). You can also switch to “In the game” (Unity engine clock) any time.';
  // 不能点时不用 disabled，和别处一样：点了会说为什么。
  const waits = busy !== null;
  const button = (text: string, act: () => void, quiet = false) => (
    <button type="button" className={`xs-btn ${quiet ? 'xs-btn--quiet' : 'xs-btn--outline'}`} aria-disabled={waits || undefined} onClick={() => { if (!waits) act(); }}>
      {text}
    </button>
  );
  return (
    <SettingRow title={zh ? '加速方式' : 'Way of speeding up'} note={<span aria-live="polite">{note}</span>} stack>
      <Choice<SpeedEngine | ''>
        label={zh ? '加速方式' : 'Way of speeding up'}
        value={effectiveEngine}
        options={[
          ['system', zh ? '系统组件（默认）' : 'System component (default)'],
          ['game', zh ? '游戏内' : 'In the game'],
        ]}
        disabled={waits || !component}
        onChange={(next) => {
          if (next) pick(next);
        }}
      />
      {asking ? (
        <>
          {button(zh ? '备份后替换' : 'Keep a copy and replace', () => void move(true, true))}
          {button(zh ? '取消' : 'Cancel', () => setAsking(false), true)}
        </>
      ) : (
        <>
          {(lost || away) && button(zh ? '安装组件' : 'Install', install)}
          {state === 'old' && button(zh ? '更新组件' : 'Update', install)}
          {away && button(zh ? '放回原来的文件' : 'Put the file back', () => void move(false), true)}
          {(state === 'ready' || state === 'old') && button(zh ? '移除组件' : 'Remove', () => void move(false), true)}
        </>
      )}
    </SettingRow>
  );
}

/** 一个按键：点一下再按键来设。鼠标侧键也算，等按键时按它不会返回上一页。 */
function KeyRow({
  field,
  title,
  note,
  keys,
  names,
  asking,
  zh,
  onAsk,
  onPick,
}: {
  field: SpeedKeyField;
  title: string;
  note: string;
  keys: SpeedKeys;
  names: Record<SpeedKeyField, string>;
  asking: boolean;
  zh: boolean;
  onAsk: (next: boolean) => void;
  onPick: (binding: string) => void;
}) {
  const button = useRef<HTMLButtonElement>(null);
  const [held, setHeld] = useState<string[]>([]);
  const [refused, setRefused] = useState('');
  const live = useRef({ keys, names, zh, onAsk, onPick });
  live.current = { keys, names, zh, onAsk, onPick };

  useEffect(() => {
    if (!asking) return;
    setHeld([]);
    setRefused('');
    let lone = false;
    const mine = (event: Event) => {
      event.preventDefault();
      event.stopImmediatePropagation();
    };
    const pick = (binding: string) => {
      const now = live.current;
      const other = takenBy(now.keys, field, binding);
      if (binding && !other) {
        now.onAsk(false);
        if (binding !== now.keys[field]) now.onPick(binding);
        return;
      }
      setRefused(
        other
          ? now.zh
            ? `“${bindingLabel(binding, true)}”已用于“${now.names[other]}”，请换一个按键。`
            : `${bindingLabel(binding, false)} is already used for “${now.names[other]}”. Press another key.`
          : now.zh
            ? '无法使用这个按键，请换一个。按 Esc 取消。'
            : 'That key cannot be used. Press another, or Esc to cancel.',
      );
    };
    const down = (event: KeyboardEvent) => {
      mine(event);
      if (event.repeat) return;
      setHeld(heldNames(event));
      lone = event.code === 'ControlLeft' && !event.shiftKey && !event.altKey && !event.metaKey;
      if (isModifierCode(event.code)) return;
      if (event.code === 'Escape') live.current.onAsk(false);
      else pick(event.metaKey ? '' : bindingOf(event, keyOfCode(event.code)));
    };
    const up = (event: KeyboardEvent) => {
      mine(event);
      setHeld(heldNames(event));
      if (lone && event.code === 'ControlLeft' && field === 'toggle') pick(LONE_CTRL);
      lone = false;
    };
    const mouse = (event: MouseEvent) => {
      lone = false;
      const key = keyOfMouse(event.button);
      if (key) {
        mine(event);
        // The page goes back on release, so the key is only taken then, while this still listens.
        if (event.type === 'mouseup') pick(bindingOf(event, key));
      } else if (event.type === 'mousedown' && !button.current?.contains(event.target as Node)) {
        live.current.onAsk(false);
      }
    };
    const leave = () => live.current.onAsk(false);
    window.addEventListener('keydown', down, true);
    window.addEventListener('keyup', up, true);
    window.addEventListener('mousedown', mouse, true);
    window.addEventListener('mouseup', mouse, true);
    window.addEventListener('blur', leave);
    return () => {
      window.removeEventListener('keydown', down, true);
      window.removeEventListener('keyup', up, true);
      window.removeEventListener('mousedown', mouse, true);
      window.removeEventListener('mouseup', mouse, true);
      window.removeEventListener('blur', leave);
    };
  }, [asking, field]);

  const current = keys[field];
  const label = current === null ? (zh ? '尚未读取' : 'Not known yet') : bindingLabel(current, zh) || (zh ? '未设置' : 'Not set');
  const wait = field === 'toggle'
    ? zh ? '请按下要使用的按键，也可以只按左 Ctrl。按 Esc 取消。' : 'Press the key to use, or left Ctrl alone. Esc cancels.'
    : zh ? '请按下要使用的按键，按 Esc 取消。' : 'Press the key to use. Esc cancels.';
  return (
    <SettingRow title={title} note={<span aria-live="polite">{asking ? refused || wait : note}</span>}>
      <button
        type="button"
        className="xs-btn xs-btn--quiet"
        aria-label={zh ? `清除“${title}”的按键` : `Clear the key for “${title}”`}
        aria-disabled={current === '' || undefined}
        title={current === '' ? (zh ? '尚未设置按键' : 'No key is set') : undefined}
        onClick={() => {
          if (current !== '') onPick('');
        }}
      >
        {zh ? '清除' : 'Clear'}
      </button>
      <button
        ref={button}
        type="button"
        className="xs-btn xs-btn--outline xs-speed-key"
        aria-pressed={asking}
        aria-label={zh ? `“${title}”的按键：${label}，点击后更改` : `Key for “${title}”: ${label}. Click to change`}
        data-empty={!current || undefined}
        onClick={() => onAsk(!asking)}
      >
        <span>{asking ? (held.length ? `${held.join(' + ')} + …` : zh ? '请按键…' : 'Press a key…') : label}</span>
      </button>
    </SettingRow>
  );
}

/** 加速模组的几项设置，放在它的介绍页里。模组停用时照样能设。 */
export function GameSpeedSection({ installationId, enabled, zh }: { installationId: string; enabled: boolean; zh: boolean }) {
  const { settings, unread, unsaved, read, change } = useGameSpeed(installationId);
  const [own, setOwn] = useState(false);
  const [asking, setAsking] = useState<SpeedKeyField | null>(null);

  const rows: Array<[SpeedKeyField, string, string]> = zh
    ? [
        ['toggle', '开关加速', '按一次开启，再按一次关闭。'],
        ['faster', '加快一档', '每按一次，倍数提高一档。'],
        ['slower', '减慢一档', '每按一次，倍数降低一档。'],
        ['hold', '按住时加速', '按住期间临时加速，松开后结束。'],
      ]
    : [
        ['toggle', 'Turn speed-up on or off', 'Press once to turn it on, again to turn it off.'],
        ['faster', 'One step faster', 'Each press raises the speed by one step.'],
        ['slower', 'One step slower', 'Each press lowers the speed by one step.'],
        ['hold', 'Speed up while held', 'Only while the key is held down.'],
      ];
  const names = Object.fromEntries(rows.map(([field, title]) => [field, title])) as Record<SpeedKeyField, string>;
  const when = zh ? '修改后回到游戏里马上生效，游戏未运行时在下次启动游戏时生效。' : 'Changes apply as soon as you return to the game, or the next time it starts.';
  const off = zh ? '启用这个模组后才会生效。' : 'These take effect once this mod is turned on.';
  const phone = zh ? '手机版请在游戏内设置。' : 'On a phone, set these inside the game.';
  const preset = PRESETS.find((times) => Number(times) === settings?.speed);
  const speed = settings?.speed ?? null;
  const times: Times | '' = own ? 'own' : preset ?? (speed === null ? '' : 'own');
  const unknown = Boolean(settings && hasUnknown(settings));
  const switchNote = zh ? '与游戏内的加速开关是同一个。' : 'The same switch as the one inside the game.';

  return (
    <section className="xs-speed" aria-labelledby="xs-speed-title">
      <h2 className="xs-h-section xs-page-section" id="xs-speed-title">
        {zh ? '加速设置' : 'Speed settings'}
      </h2>
      <p className="xs-mdoc-lead-in" aria-live="polite">
        {unsaved
          ? zh ? `未能保存加速设置：${errorText(unsaved, zh)}` : `The speed settings could not be saved: ${errorText(unsaved, zh)}`
          : <Sentences texts={enabled ? [when, phone] : [`${off}${zh ? '' : ' '}${phone}`, when]} zh={zh} />}
      </p>
      {unknown && (
        <p className="xs-mdoc-lead-in xs-speed-unknown">
          <Sentences
            texts={zh
              ? ['进入一次游戏后，这里才会显示你在游戏里现在的设置。', '在那之前，这里只保存你修改的项目，其余保持不变。']
              : ['Your current in-game settings appear here after you have started the game once.', 'Until then, only what you change here is saved, and the rest stays as it is.']}
            zh={zh}
          />
        </p>
      )}
      {settings ? (
        <>
          <div className="xs-rows">
            {/* 开关只有开和关两种样子，还不知道时换成两个都没选中的选项。 */}
            {unknown ? (
              <SettingRow title={zh ? '开启加速' : 'Speed up'} note={switchNote}>
                <Choice<'on' | 'off' | ''>
                  label={zh ? '开启加速' : 'Speed up'}
                  value={settings.on === null ? '' : settings.on ? 'on' : 'off'}
                  options={[
                    ['on', zh ? '开启' : 'On'],
                    ['off', zh ? '关闭' : 'Off'],
                  ]}
                  onChange={(next) => change({ on: next === 'on' })}
                />
              </SettingRow>
            ) : (
              <SwitchRow title={zh ? '开启加速' : 'Speed up'} note={switchNote} checked={settings.on === true} onChange={(on) => change({ on })} />
            )}
            <SettingRow title={zh ? '加速倍数' : 'Speed'} note={zh ? '开启加速后的游戏速度。' : 'How fast the game runs while speed-up is on.'}>
              <Choice<Times | ''>
                label={zh ? '加速倍数' : 'Speed'}
                value={times}
                options={[
                  ...PRESETS.map((value): [Times, string] => [value, zh ? `${value} 倍` : `${value}×`]),
                  ['own', zh ? '自定义' : 'Custom'],
                ]}
                onChange={(next) => {
                  setOwn(next === 'own');
                  if (next !== 'own') change({ speed: Number(next) });
                }}
              />
            </SettingRow>
            {times === 'own' && (
              <SettingRow
                title={zh ? '自定义倍数' : 'Custom speed'}
                note={speed === null
                  ? zh ? '拖动滑块后才会保存，100% 是原速。' : 'Saved once you move the slider; 100% is normal speed.'
                  : zh ? `当前为 ${speed} 倍，100% 是原速。选中滑块后可用方向键微调。` : `Now ${speed}×; 100% is normal speed. Use the arrow keys for small steps.`}
              >
                <Range
                  label={zh ? '自定义倍数' : 'Custom speed'}
                  value={Math.round((speed ?? 1) * 100)}
                  min={(settings.engine ?? 'system') === 'system' ? 25 : 10}
                  max={1000}
                  onCommit={(next) => change({ speed: next / 100 })}
                />
              </SettingRow>
            )}
            <SettingRow
              title={zh ? '每次加减多少' : 'Size of one step'}
              note={zh ? '用按键或游戏里的加减按钮时，一次改变的倍数。最高可以加到 100 倍。' : 'How much the keys and the buttons in the game change the speed at a time. It goes up to 100×.'}
            >
              <Choice<string>
                label={zh ? '每次加减多少' : 'Size of one step'}
                value={settings.step === null ? '' : String(settings.step)}
                options={[...new Set([...STEPS, ...(settings.step === null ? [] : [settings.step])])]
                  .sort((a, b) => a - b)
                  .map((step): [string, string] => [String(step), zh ? `${step} 倍` : `${step}×`])}
                onChange={(next) => change({ step: Number(next) })}
              />
            </SettingRow>
            <EngineRow installationId={installationId} engine={settings.engine} zh={zh} onPick={(engine) => change({ engine })} onMoved={() => void read()} />
            {rows.map(([field, title, note]) => (
              <KeyRow
                key={field}
                field={field}
                title={title}
                note={note}
                keys={settings}
                names={names}
                asking={asking === field}
                zh={zh}
                onAsk={(next) => setAsking((now) => (next ? field : now === field ? null : now))}
                onPick={(binding) => change({ [field]: binding })}
              />
            ))}
          </div>
          <p className="xs-muted xs-small xs-mdoc-target">
            {zh ? '按键已被游戏内的其他功能占用时，游戏会保留原来的按键。' : 'If another feature in the game already uses a key, the game keeps the previous one.'}
          </p>
        </>
      ) : unread ? (
        <p className="xs-note xs-mdoc-miss">
          <span>{zh ? `未能读取加速设置：${errorText(unread, zh)}` : `The speed settings could not be read: ${errorText(unread, zh)}`}</span>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => void read()}>
            {zh ? '重试' : 'Try again'}
          </button>
        </p>
      ) : (
        <p className="xs-muted">{zh ? '正在读取加速设置…' : 'Loading the speed settings…'}</p>
      )}
    </section>
  );
}
