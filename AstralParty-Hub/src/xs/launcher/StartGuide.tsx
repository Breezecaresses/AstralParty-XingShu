import { useEffect, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { useLaunch } from './launchController';
import { useLaunchNotes } from './launchNotes';
import { NoteButton } from './ModActions';
import { BATCH_KEY, LOADERS_KEY, useMods } from './modsController';
import { fileNames, startPhase, startSteps, type StartMemory, type StepState } from './otherLoaders';
import './steps.css';

/**
 * 主页左边给第一次用的人看的四步：找到游戏、停用其他插件、启用模组、启动游戏。
 * 模组装好星枢时全是停用的，不领着做这几步，启动以后游戏里什么都没有。
 */
const DONE = 'xingshu.start.done';
/** 这次打开以后显示着没有。去别的页面再回来，还是原来那样。 */
let shown: StartMemory = null;

const finished = () => {
  try {
    return localStorage.getItem(DONE) === '1';
  } catch {
    return false;
  }
};
const finish = () => {
  try {
    localStorage.setItem(DONE, '1');
  } catch {
    // 存不进去时，下次打开会再显示一次。
  }
};

export function useStartGuide(): { open: boolean; modsOn: boolean; close: () => void } {
  const launch = useLaunch();
  const mods = useMods();
  const [, redraw] = useState(0);
  // 原版立绘是游戏自己的设置，在 Steam 上本来就开着，不算启用过模组。别的渠道本来是关的，开着就是玩家启用过。
  const steam = launch.target.channel.startsWith('STEAM');
  const modsOn = mods.mine.some((item) => item.enabled && !(item.native && steam));
  const connected = Boolean(launch.session?.runtimeVersion);
  const phase = startPhase({
    memory: shown ?? (finished() ? 'over' : null),
    looking: Boolean(launch.target.busy),
    game: Boolean(launch.installationId),
    ready: mods.listed,
    modsOn,
    connected,
  });
  useEffect(() => {
    shown = phase;
    // 连上过一次就算走完了。
    if (phase === 'over' || phase === 'linked') finish();
  }, [phase]);
  return {
    open: phase === 'open' || phase === 'linked',
    modsOn,
    close: () => {
      shown = 'over';
      finish();
      redraw((value) => value + 1);
    },
  };
}

function Step({ no, state, title, count, note, children, zh }: { no: number; state: StepState; title: string; count?: string; note?: ReactNode; children?: ReactNode; zh: boolean }) {
  return (
    <li className="xs-step" data-state={state} aria-current={state === 'now' ? 'step' : undefined}>
      <span className="xs-step-no" aria-hidden="true">
        {no}
      </span>
      <div className="xs-step-head">
        <div className="xs-step-title">
          <h3 className="xs-h-section">
            {title}
            {count && <span className="xs-muted">{count}</span>}
            {state === 'done' && <span className="xs-sr">{zh ? '，已完成' : ', done'}</span>}
          </h3>
        </div>
      </div>
      {state === 'now' && (
        <div className="xs-step-body">
          <p className="xs-step-note">{note}</p>
          {children && <div className="xs-start-acts">{children}</div>}
        </div>
      )}
    </li>
  );
}

export function StartGuide({ modsOn, onClose }: { modsOn: boolean; onClose: () => void }) {
  const launch = useLaunch();
  const mods = useMods();
  const { plugin } = useLaunchNotes();
  const { zh } = launch;
  const game = Boolean(launch.installationId);
  const connected = Boolean(launch.session?.runtimeVersion);
  const running = launch.action === 'running';
  const asking = mods.loadersToAsk;
  // 刚选好游戏位置，还没看完里面有什么，先不往后走。
  const checking = game && !mods.ready;
  const [find, stop, enable, start] = startSteps({ game, asking: checking || asking.length > 0, modsOn, connected });

  const off = Boolean(mods.pendingKey) || launch.busy || running;
  const names = fileNames(asking, zh);
  const quitFirst = zh ? '请先退出游戏，再继续。' : 'Quit the game first.';
  const native = mods.mine.find((item) => item.native);
  // 插件现在装不上时，先说原因。文件被别的插件换过的不算：点了启用会列出文件，备份后就能装。
  const blocked = plugin && launch.pluginIssue?.kind !== 'files' ? plugin : null;
  const enabling = mods.pendingKey === BATCH_KEY;
  const stopping = mods.pendingKey === LOADERS_KEY;

  return (
    <section className="xs-start" aria-labelledby="xs-start">
      <div className="xs-start-head">
        <h2 className="xs-h-section" id="xs-start">
          {zh ? '开始使用' : 'Getting started'}
        </h2>
        <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={onClose}>
          {connected ? (zh ? '知道了' : 'Got it') : zh ? '不再显示' : 'Hide this'}
        </button>
      </div>
      <ol className="xs-steps">
        <Step
          zh={zh}
          no={1}
          state={find}
          title={zh ? '找到游戏' : 'Find the game'}
          count={game ? launch.channelShort : undefined}
          note={zh ? '星枢需要知道《吉星派对》的安装位置，选择一次后会自动记住。' : 'XingShu needs to know where Astral Party is installed. You only pick it once.'}
        >
          <button type="button" className="xs-btn xs-btn--primary" onClick={() => launch.setLocationOpen(true)}>
            {zh ? '选择游戏位置' : 'Pick the game folder'}
          </button>
        </Step>
        <Step
          zh={zh}
          no={2}
          state={stop}
          title={zh ? '停用其他插件' : 'Turn off other plugins'}
          // 没查到时不写“未发现”：这里只认得随游戏加载的几个文件，其余的冲突在启用模组时才查。
          count={
            stop !== 'done'
              ? undefined
              : mods.loaders?.active.length
                ? zh ? '已选择保留' : 'Kept'
                : mods.loaders?.aside.length
                  ? zh ? '已停用' : 'Off'
                  : undefined
          }
          note={
            checking
              ? zh ? '正在检查游戏文件夹…' : 'Checking the game folder…'
              : running
                ? quitFirst
                : zh
                  ? `游戏还会加载其他插件（${names}），可能与星枢冲突。停用后文件仍会保留，可随时恢复。如果用它换过立绘或语音，请先在原来的工具中还原。`
                  : `Another plugin loads with the game (${names}) and may clash with XingShu. Its files are kept and can be put back. If it replaced artwork or voices, restore them in that tool first.`
          }
        >
          {!checking && (
            <>
              <NoteButton
                note={{
                  action: stopping ? (zh ? '停用中' : 'Turning off') : zh ? '停用' : 'Turn off',
                  words: zh ? ['停用', '停用中'] : ['Turn off', 'Turning off'],
                  waiting: stopping,
                  locked: running,
                  run: () => void mods.moveLoaders(asking, false),
                }}
              />
              <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={off || undefined} onClick={() => !off && mods.keepLoaders()}>
                {zh ? '保留' : 'Keep it'}
              </button>
            </>
          )}
        </Step>
        <Step
          zh={zh}
          no={3}
          state={enable}
          title={zh ? '启用模组' : 'Turn on mods'}
          count={modsOn ? (zh ? `已启用 ${mods.enabledCount} 个` : `${mods.enabledCount} on`) : undefined}
          note={
            running
              ? quitFirst
              : blocked
                ? blocked.line
                : [
                    native?.enabled
                      ? zh ? '除“原版立绘”外，模组目前都是停用的，启用后可在右侧随时调整。' : 'Apart from Original artwork, every mod is off for now. You can adjust them on the right at any time. '
                      : zh ? '模组目前都是停用的，启用后可在右侧随时调整。' : 'Every mod is off for now. You can adjust them on the right at any time. ',
                    native?.canSwitch && !native.enabled
                      ? zh ? '其中“原版立绘”会显示未和谐的立绘，直播时请留意。' : 'Original artwork shows uncensored art, so mind it when streaming.'
                      : '',
                  ].join('')
          }
        >
          {blocked ? (
            <NoteButton note={blocked} />
          ) : (
            <button
              type="button"
              className="xs-btn xs-btn--primary"
              aria-disabled={off || undefined}
              aria-busy={enabling || undefined}
              onClick={() => !off && void mods.enableAllOfficial()}
            >
              {zh ? '启用全部官方模组' : 'Turn on all official mods'}
            </button>
          )}
          <Link className="xs-btn xs-btn--quiet" to="/extensions/launcher">
            {zh ? '自行挑选' : 'Pick my own'}
          </Link>
        </Step>
        <Step
          zh={zh}
          no={4}
          state={start}
          title={zh ? '启动游戏' : 'Launch the game'}
          count={connected ? (zh ? '已连接，在游戏中按 F1 打开设置' : 'Connected. Press F1 in the game for settings') : undefined}
          note={
            running
              ? zh
                ? '游戏已启动，进入大厅后会自动连接。连接后按 F1 或点击悬浮球，即可打开星枢的设置。'
                : 'The game is running and connects once you reach the lobby. Then press F1 or click the floating ball to open the XingShu settings.'
              : zh
                ? '点击下方的“启动游戏”。进入游戏后，按 F1 或点击悬浮球即可打开星枢的设置。'
                : 'Click “Launch game” below. In the game, press F1 or click the floating ball to open the XingShu settings.'
          }
        />
      </ol>
    </section>
  );
}
